using System.Collections;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;

namespace TeamPulse.Notification.Delivery;

/// <summary>
/// The local sink (<c>NotificationLog__Target=otlp</c>, research R9, D27): a second OpenTelemetry
/// logger provider, separate from the host's, whose resource carries
/// <c>service.name=notification</c> and <c>teampulse.log_stream=notifications</c>. Loki indexes the
/// latter as the label <c>teampulse_log_stream</c>, so entries appear only under that label and
/// never in the worker's operational logs. Each entry is one record: the body is the entry's JSON,
/// with <c>notificationId</c>, <c>kind</c>, <c>userId</c> and <c>correlationId</c> as attributes.
/// "Written" means the provider flushed within <c>NotificationLog__FlushTimeoutMs</c>.
/// </summary>
public sealed class OtlpNotificationSink : INotificationSink, IDisposable
{
    #region Constants and fields

    /// <summary>The resource's <c>service.name</c>.</summary>
    public const string ServiceName = "notification";

    /// <summary>The resource attribute Loki indexes as <c>teampulse_log_stream</c>.</summary>
    public const string LogStreamAttribute = "teampulse.log_stream";

    /// <summary>The value of <see cref="LogStreamAttribute"/> for notification entries.</summary>
    public const string LogStream = "notifications";

    /// <summary>The records' category.</summary>
    public const string Category = "TeamPulse.Notification.Entries";

    /// <summary>The records' event ID.</summary>
    private static readonly EventId EntryEvent = new(6100, "notification_entry");

    /// <summary>The private container that owns the provider and its exporter.</summary>
    private readonly ServiceProvider _services;

    /// <summary>The logger whose records go only to this provider.</summary>
    private readonly ILogger _logger;

    /// <summary>The provider, flushed after each entry.</summary>
    private readonly LoggerProvider _provider;

    /// <summary>The clock for <c>deliveredAt</c>.</summary>
    private readonly TimeProvider _time;

    /// <summary>How long a flush may take.</summary>
    private readonly int _flushTimeoutMs;

    #endregion

    #region Constructors

    /// <summary>Creates the sink with the OTLP exporter at <see cref="NotificationLogOptions.OtlpEndpoint"/>.</summary>
    /// <param name="options">The validated settings.</param>
    /// <param name="time">The clock for <c>deliveredAt</c>.</param>
    public OtlpNotificationSink(NotificationLogOptions options, TimeProvider time)
        : this(options, time, logging => logging.AddOtlpExporter(exporter => exporter.Endpoint = new Uri(options.OtlpEndpoint!)))
    {
    }

    /// <summary>Creates the sink with the exporter <paramref name="addExporter"/> adds, for tests.</summary>
    /// <param name="options">The validated settings.</param>
    /// <param name="time">The clock for <c>deliveredAt</c>.</param>
    /// <param name="addExporter">Adds the exporter to the provider's options.</param>
    public OtlpNotificationSink(NotificationLogOptions options, TimeProvider time, Action<OpenTelemetryLoggerOptions> addExporter)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(addExporter);
        _time = time;
        _flushTimeoutMs = options.FlushTimeoutMs;

        // A container of its own: the host's logging (console, operational OTLP export) never sees
        // these records, and this provider never sees the host's.
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddOpenTelemetry(otel =>
        {
            otel.IncludeFormattedMessage = true;
            otel.IncludeScopes = false;
            otel.SetResourceBuilder(ResourceBuilder.CreateEmpty()
                .AddService(ServiceName)
                .AddAttributes([new KeyValuePair<string, object>(LogStreamAttribute, LogStream)]));
            addExporter(otel);
        }));
        _services = services.BuildServiceProvider();
        _logger = _services.GetRequiredService<ILoggerFactory>().CreateLogger(Category);
        _provider = _services.GetRequiredService<LoggerProvider>();
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task WriteAsync(NotificationEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var json = entry.ToJson(_time.GetUtcNow());
        _logger.Log(LogLevel.Information, EntryEvent, new EntryState(entry, json), null, static (state, _) => state.Json);
        bool flushed;
        try
        {
            flushed = _provider.ForceFlush(_flushTimeoutMs);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new SinkFailedException("The notification log provider failed to flush.", ex);
        }

        if (!flushed)
        {
            throw new SinkFailedException("The notification log provider didn't flush within NotificationLog__FlushTimeoutMs.");
        }

        return Task.CompletedTask;
    }

    /// <summary>Flushes and disposes the provider.</summary>
    public void Dispose() => _services.Dispose();

    #endregion

    #region Nested types

    /// <summary>One record's state: the entry's attributes, and its JSON as the body.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="json">The entry's JSON.</param>
    private sealed class EntryState(NotificationEntry entry, string json) : IReadOnlyList<KeyValuePair<string, object?>>
    {
        /// <summary>The attributes, then the body as the record's template.</summary>
        private readonly KeyValuePair<string, object?>[] _items =
        [
            new("notificationId", entry.NotificationId),
            new("kind", entry.Kind),
            new("userId", NotificationIds.Id(entry.UserId)),
            new("correlationId", entry.CorrelationId),
            new("{OriginalFormat}", json),
        ];

        /// <summary>The entry's JSON.</summary>
        public string Json { get; } = json;

        /// <summary>The number of items.</summary>
        public int Count => _items.Length;

        /// <summary>One item.</summary>
        public KeyValuePair<string, object?> this[int index] => _items[index];

        /// <summary>Enumerates the items.</summary>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => ((IEnumerable<KeyValuePair<string, object?>>)_items).GetEnumerator();

        /// <summary>Enumerates the items.</summary>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    #endregion
}
