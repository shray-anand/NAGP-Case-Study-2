using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Telemetry;

namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// Sends recorded events to the bus (specs/003-habits-activity-logging research R4 and R18, D20). It
/// wakes on the after-commit <see cref="OutboxSignal"/> or the poll interval, leases up to 10 due rows
/// with one conditional <c>UPDATE</c>, sends them in one <c>PutEvents</c> call, then records each
/// entry's outcome and releases the lease. Everything goes through EF Core, and no transaction stays
/// open during the call. Two tasks on one database never send a row twice in normal operation; a
/// crash while a row is leased sends it again, with the same envelope, once the lease ends (at least
/// once, FR-024).
/// </summary>
/// <typeparam name="TContext">The service's database, which maps the outbox table.</typeparam>
public sealed class OutboxPublisher<TContext> : BackgroundService
    where TContext : DbContext
{
    #region Constants and fields

    /// <summary>The most entries in one <c>PutEvents</c> call: EventBridge's limit.</summary>
    public const int BatchSize = 10;

    /// <summary>The error code recorded when a whole call fails.</summary>
    public const string CallFailedCode = "call_failed";

    /// <summary>The most published rows deleted in one retention pass.</summary>
    public const int RetentionBatchSize = 500;

    /// <summary>How long published rows are kept.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    /// <summary>How often the retention pass runs.</summary>
    public static readonly TimeSpan RetentionInterval = TimeSpan.FromMinutes(10);

    /// <summary>How long a run holds its rows: well beyond the bus call's 5 s timeout.</summary>
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(30);

    /// <summary>The source of the <c>outbox publish</c> spans, registered with the tracer.</summary>
    private static readonly ActivitySource Spans = new(TeamPulseActivitySources.Outbox);

    /// <summary>Creates the scope each batch's context is resolved in.</summary>
    private readonly IServiceScopeFactory _scopes;

    /// <summary>The bus.</summary>
    private readonly IEventBusClient _bus;

    /// <summary>The after-commit wake-up.</summary>
    private readonly OutboxSignal _signal;

    /// <summary>
    /// The poll interval and backoff cap. Read when used, never in the constructor, so invalid
    /// settings fail through startup validation, which names every failing setting.
    /// </summary>
    private readonly IOptions<OutboxOptions> _options;

    /// <summary>The bus name, read when used.</summary>
    private readonly IOptions<EventsOptions> _events;

    /// <summary>The <c>Source</c> of every entry: <c>teampulse.&lt;service&gt;</c>.</summary>
    private readonly string _source;

    /// <summary>The service's clock.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes the publish events.</summary>
    private readonly ILogger _logger;

    /// <summary>When the next retention pass is due; the first loop runs one.</summary>
    private DateTimeOffset _nextRetentionPass = DateTimeOffset.MinValue;

    #endregion

    #region Constructors

    /// <summary>Creates the publisher.</summary>
    /// <param name="scopes">Creates the scope each batch's context is resolved in.</param>
    /// <param name="bus">The bus.</param>
    /// <param name="signal">The after-commit wake-up.</param>
    /// <param name="options">The poll interval and backoff cap.</param>
    /// <param name="events">The bus name.</param>
    /// <param name="service">The service, whose name becomes the entries' source.</param>
    /// <param name="time">The service's clock.</param>
    /// <param name="loggers">Creates the <see cref="OutboxLog.Category"/> logger.</param>
    public OutboxPublisher(
        IServiceScopeFactory scopes,
        IEventBusClient bus,
        OutboxSignal signal,
        IOptions<OutboxOptions> options,
        IOptions<EventsOptions> events,
        TeamPulseServiceDescriptor service,
        TimeProvider time,
        ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(loggers);
        _scopes = scopes;
        _bus = bus;
        _signal = signal;
        _options = options;
        _events = events;
        _source = $"teampulse.{service.Name}";
        _time = time;
        _logger = loggers.CreateLogger(OutboxLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Leases, sends and records one batch of due rows.</summary>
    /// <param name="cancellationToken">Cancelled when the service stops.</param>
    /// <returns>The number of due rows found; <see cref="BatchSize"/> means more may be due.</returns>
    public async Task<int> PublishBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var messages = db.Set<OutboxMessage>();

        var now = _time.GetUtcNow();
        var due = await messages.AsNoTracking()
            .Where(m => m.PublishedAt == null && m.NextAttemptAt <= now && (m.LeasedUntil == null || m.LeasedUntil < now))
            .OrderBy(m => m.Id)
            .Select(m => m.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        if (due.Count == 0)
        {
            return 0;
        }

        // One conditional UPDATE claims the rows. Postgres re-checks the condition on every row it
        // had to wait for, so a row another publisher leased in the meantime no longer matches. The
        // claim isn't cancellable: a cancel can arrive after Postgres committed the lease, and the
        // rows would then stay leased, unseen by this run, until the lease ends.
        Guid? leaseId = Guid.NewGuid();
        DateTimeOffset? leasedUntil = now + LeaseDuration;
        await messages
            .Where(m => due.Contains(m.Id) && m.PublishedAt == null && (m.LeasedUntil == null || m.LeasedUntil < now))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(m => m.LeaseId, leaseId).SetProperty(m => m.LeasedUntil, leasedUntil),
                CancellationToken.None);
        try
        {
            await PublishLeasedAsync(db, leaseId, cancellationToken);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // The service is stopping: give the rows back at once, so the next run (another task,
            // or this one after a restart) sends them without waiting for the lease to end.
            await ReleaseLeaseAsync(leaseId);
            throw;
        }

        return due.Count;
    }

    /// <summary>Deletes up to <see cref="RetentionBatchSize"/> rows published more than 7 days ago.</summary>
    /// <param name="cancellationToken">Cancelled when the service stops.</param>
    /// <returns>The number of rows deleted.</returns>
    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var messages = db.Set<OutboxMessage>();
        var cutoff = _time.GetUtcNow() - Retention;
        var expired = await messages.AsNoTracking()
            .Where(m => m.PublishedAt < cutoff)
            .OrderBy(m => m.PublishedAt)
            .Select(m => m.Id)
            .Take(RetentionBatchSize)
            .ToListAsync(cancellationToken);
        return expired.Count == 0 ? 0 : await messages.Where(m => expired.Contains(m.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    #endregion

    #region Protected methods

    /// <summary>
    /// Runs until the service stops: a retention pass when due, then batches until one isn't full,
    /// then a wait for the signal or the poll interval. A failure is logged and retried after the
    /// interval, so a database outage never stops the service.
    /// </summary>
    /// <param name="stoppingToken">Cancelled when the service stops.</param>
    /// <returns>A task that completes when the service stops.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            var batchWasFull = false;
            try
            {
                if (_time.GetUtcNow() >= _nextRetentionPass)
                {
                    _nextRetentionPass = _time.GetUtcNow() + RetentionInterval;
                    await DeleteExpiredAsync(stoppingToken);
                }

                batchWasFull = await PublishBatchAsync(stoppingToken) == BatchSize;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Any failure must be retried, never stop the publisher; the type is logged.
            catch (Exception e)
#pragma warning restore CA1031
            {
                OutboxLog.PublisherFailed(_logger, e.GetType().Name);
            }

            if (batchWasFull)
            {
                continue;
            }

            try
            {
                await _signal.WaitAsync(_options.Value.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Releases the unpublished rows held by <paramref name="leaseId"/> when the service stops. It
    /// uses a new scope, because the cancel may have broken the batch's connection, and runs to the
    /// end whatever the stopping token says.
    /// </summary>
    private async Task ReleaseLeaseAsync(Guid? leaseId)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        await db.Set<OutboxMessage>()
            .Where(m => m.LeaseId == leaseId && m.PublishedAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(m => m.LeaseId, (Guid?)null).SetProperty(m => m.LeasedUntil, (DateTimeOffset?)null),
                CancellationToken.None);
    }

    /// <summary>Sends the rows held by <paramref name="leaseId"/> and records each outcome.</summary>
    private async Task PublishLeasedAsync(TContext db, Guid? leaseId, CancellationToken cancellationToken)
    {
        var rows = await db.Set<OutboxMessage>().Where(m => m.LeaseId == leaseId).OrderBy(m => m.Id).ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return;
        }

        using var span = Spans.StartActivity("outbox publish", ActivityKind.Producer, default(ActivityContext), links: Links(rows));
        span?.SetTag("messaging.system", "aws_eventbridge");
        span?.SetTag("messaging.batch.message_count", rows.Count);

        var busName = _events.Value.BusName;
        var entries = rows.Select(r => new BusEntry(_source, r.DetailType, r.Detail, busName, r.OccurredAt)).ToList();
        IReadOnlyList<BusEntryResult>? results = null;
        try
        {
            results = await _bus.PutEventsAsync(entries, cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The call itself failed: bus down, timeout or a refused request. Every row waits.
        }

        var finished = _time.GetUtcNow();
        if (results is null)
        {
            foreach (var row in rows)
            {
                row.MarkFailed(CallFailedCode, finished, _options.Value.MaxBackoff);
            }

            var types = string.Join(',', rows.Select(r => r.DetailType).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
            OutboxLog.BatchPublishFailed(_logger, rows.Count, types, CallFailedCode, rows.Max(r => r.Attempts));
            span?.SetStatus(ActivityStatusCode.Error, CallFailedCode);
        }
        else
        {
            Record(rows, results, finished);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Links the batch span to each row's stored request trace, so a member's click can be followed to the bus (FR-027).</summary>
    private static List<ActivityLink> Links(List<OutboxMessage> rows)
    {
        var links = new List<ActivityLink>();
        foreach (var row in rows)
        {
            if (Read(row, "traceparent") is { } traceparent && ActivityContext.TryParse(traceparent, null, out var context))
            {
                links.Add(new ActivityLink(context));
            }
        }

        return links;
    }

    /// <summary>Applies each entry's result to its row and logs it.</summary>
    private void Record(List<OutboxMessage> rows, IReadOnlyList<BusEntryResult> results, DateTimeOffset now)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var result = i < results.Count ? results[i] : new BusEntryResult("missing_result");
            if (result.IsAccepted)
            {
                row.MarkPublished(now);
                OutboxLog.EventPublished(_logger, row.Id, row.DetailType, Read(row, "correlationId") ?? "unknown");
            }
            else
            {
                row.MarkFailed(result.ErrorCode!, now, _options.Value.MaxBackoff);
                OutboxLog.EventPublishFailed(_logger, row.Id, row.DetailType, row.LastError!, row.Attempts);
            }
        }
    }

    /// <summary>A top-level string property of the stored envelope, or null.</summary>
    private static string? Read(OutboxMessage row, string property)
    {
        try
        {
            using var envelope = JsonDocument.Parse(row.Detail);
            return envelope.RootElement.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    #endregion
}
