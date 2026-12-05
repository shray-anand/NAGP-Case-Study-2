using System.Collections.Concurrent;
using System.Text.Json;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Notification.Delivery;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// Stands in for the OTLP and CloudWatch sinks: keeps every entry, checks each against
/// <c>contracts/notifications/notification-entry.schema.json</c> (FR-020) and can be told to fail.
/// <see cref="AssertValid"/> fails when any entry broke the schema.
/// </summary>
public sealed class RecordingNotificationSink : INotificationSink
{
    #region Constants and fields

    /// <summary>The entry schema, loaded once.</summary>
    private static readonly Lazy<EventSchema> Schema =
        new(() => ContractSchema.LoadJsonSchema("contracts", "notifications", "notification-entry.schema.json"));

    /// <summary>The entries, in write order.</summary>
    private readonly ConcurrentQueue<RecordedEntry> _entries = new();

    /// <summary>Schema differences found so far.</summary>
    private readonly ConcurrentQueue<string> _violations = new();

    /// <summary>Guards <see cref="_failuresLeft"/>.</summary>
    private readonly Lock _gate = new();

    /// <summary>The clock for <c>deliveredAt</c>.</summary>
    private readonly TimeProvider _time;

    /// <summary>How many coming writes fail.</summary>
    private int _failuresLeft;

    /// <summary>Writes in progress.</summary>
    private int _writing;

    /// <summary>The most writes in progress at once.</summary>
    private int _maxWriting;

    #endregion

    #region Constructors

    /// <summary>Creates the sink.</summary>
    /// <param name="time">The clock for <c>deliveredAt</c>.</param>
    public RecordingNotificationSink(TimeProvider time)
    {
        _time = time;
    }

    #endregion

    #region Properties

    /// <summary>Every entry written, in order.</summary>
    public IReadOnlyList<RecordedEntry> Entries => [.. _entries];

    /// <summary>How long each write takes, to widen race windows.</summary>
    public TimeSpan WriteDelay { get; set; }

    /// <summary>When set, a write whose entry matches fails with <see cref="SinkFailedException"/>.</summary>
    public Func<NotificationEntry, bool>? FailWhen { get; set; }

    /// <summary>The most writes in progress at once.</summary>
    public int MaxConcurrentWrites
    {
        get
        {
            lock (_gate)
            {
                return _maxWriting;
            }
        }
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task WriteAsync(NotificationEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_gate)
        {
            _writing++;
            _maxWriting = Math.Max(_maxWriting, _writing);
        }

        try
        {
            if (WriteDelay > TimeSpan.Zero)
            {
                await Task.Delay(WriteDelay, cancellationToken);
            }

            lock (_gate)
            {
                if (_failuresLeft > 0)
                {
                    _failuresLeft--;
                    throw new SinkFailedException("The recording sink was told to fail.");
                }
            }

            if (FailWhen?.Invoke(entry) == true)
            {
                throw new SinkFailedException("The recording sink was told to fail this entry.");
            }
        }
        finally
        {
            lock (_gate)
            {
                _writing--;
            }
        }

        var json = entry.ToJson(_time.GetUtcNow());
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement.Clone();
        foreach (var difference in Schema.Value.Check(root))
        {
            _violations.Enqueue($"{entry.Kind}: {difference}");
        }

        _entries.Enqueue(new RecordedEntry(entry, json, root));
    }

    /// <summary>Makes the next <paramref name="count"/> writes fail with <see cref="SinkFailedException"/>.</summary>
    /// <param name="count">How many.</param>
    public void FailNext(int count)
    {
        lock (_gate)
        {
            _failuresLeft = count;
        }
    }

    /// <summary>The entries with this identity.</summary>
    /// <param name="notificationId">The identity.</param>
    /// <returns>The matching entries.</returns>
    public IReadOnlyList<RecordedEntry> WithId(string notificationId) =>
        [.. _entries.Where(e => e.Entry.NotificationId == notificationId)];

    /// <summary>The entries of one kind for one member.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="userId">The member.</param>
    /// <returns>The matching entries.</returns>
    public IReadOnlyList<RecordedEntry> For(string kind, Guid userId) =>
        [.. _entries.Where(e => e.Entry.Kind == kind && e.Entry.UserId == userId)];

    /// <summary>Fails when any written entry broke the entry schema.</summary>
    /// <exception cref="InvalidOperationException">An entry broke the schema.</exception>
    public void AssertValid()
    {
        if (!_violations.IsEmpty)
        {
            throw new InvalidOperationException(
                $"FR-020: {_violations.Count} schema differences in written entries:\n{string.Join('\n', _violations)}");
        }
    }

    #endregion
}
