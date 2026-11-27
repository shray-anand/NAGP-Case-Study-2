using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Correlation;

namespace TeamPulse.BuildingBlocks.Logging;

/// <summary>
/// Writes one flat JSON object per line (data-model.md section 4 <c>LogEntry</c>, research R2):
/// <c>timestamp</c>, <c>level</c>, <c>service</c>, <c>category</c> and <c>message</c>, plus
/// <c>correlationId</c>, <c>traceId</c>, <c>spanId</c>, <c>eventName</c>, <c>exception</c> and the
/// message template's properties when present. Scopes are not nested.
/// </summary>
public sealed partial class TeamPulseJsonFormatter : ConsoleFormatter, IDisposable
{
    #region Constants and fields

    /// <summary>The name the console provider selects this formatter by.</summary>
    public const string FormatterName = "teampulse-json";

    /// <summary>Relaxed escaping, so messages stay readable in Loki and CloudWatch.</summary>
    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The options change subscription, released on dispose.</summary>
    private readonly IDisposable? _reload;

    /// <summary>The current options, replaced when configuration reloads.</summary>
    private TeamPulseJsonFormatterOptions _options;

    #endregion

    #region Constructors

    /// <summary>Creates the formatter and follows later changes to its options.</summary>
    /// <param name="options">The formatter options.</param>
    public TeamPulseJsonFormatter(IOptionsMonitor<TeamPulseJsonFormatterOptions> options)
        : base(FormatterName)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.CurrentValue;
        _reload = options.OnChange(updated => _options = updated);
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Countable events (the catalog in data-model.md section 4) use snake_case names such as
    /// <c>auth_failed</c>. Framework event names are PascalCase and aren't written as
    /// <c>eventName</c>, so metric filters only ever see catalog events.
    /// </summary>
    /// <param name="name">The entry's event name, if any.</param>
    /// <returns>True when the name is snake_case with at least one underscore.</returns>
    public static bool IsCountableEventName(string? name) => name is not null && CountableEventName().IsMatch(name);

    /// <summary>
    /// Writes the entry as one JSON line. Each field is written once: the fixed fields win over scope
    /// values, and both win over the message template's properties. Empty entries are skipped.
    /// </summary>
    /// <typeparam name="TState">The entry's state type.</typeparam>
    /// <param name="logEntry">The entry to write.</param>
    /// <param name="scopeProvider">The active scopes, if scopes are enabled.</param>
    /// <param name="textWriter">The console output.</param>
    public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider, TextWriter textWriter)
    {
        ArgumentNullException.ThrowIfNull(textWriter);
        var message = logEntry.Formatter(logEntry.State, logEntry.Exception);
        if (logEntry.Exception is null && string.IsNullOrEmpty(message))
        {
            return;
        }

        var buffer = new ArrayBufferWriter<byte>(512);
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            var written = new HashSet<string>(StringComparer.Ordinal);
            writer.WriteStartObject();
            WriteString(writer, written, "timestamp", DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            WriteString(writer, written, "level", logEntry.LogLevel.ToString());
            WriteString(writer, written, "service", _options.Service);
            WriteString(writer, written, "category", logEntry.Category);
            WriteString(writer, written, "message", message);

            if (IsCountableEventName(logEntry.EventId.Name))
            {
                WriteString(writer, written, "eventName", logEntry.EventId.Name!);
            }

            scopeProvider?.ForEachScope(
                static (scope, state) =>
                {
                    if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
                    {
                        foreach (var pair in pairs)
                        {
                            if (IsWrittenScopeKey(pair.Key) && pair.Value is string value)
                            {
                                WriteString(state.Writer, state.Written, pair.Key, value);
                            }
                        }
                    }
                },
                (Writer: writer, Written: written));

            var activity = Activity.Current;
            if (activity is not null)
            {
                WriteString(writer, written, "traceId", activity.TraceId.ToHexString());
                WriteString(writer, written, "spanId", activity.SpanId.ToHexString());
            }

            if (logEntry.Exception is not null)
            {
                WriteString(writer, written, "exception", logEntry.Exception.ToString());
            }

            if (logEntry.State is IEnumerable<KeyValuePair<string, object?>> properties)
            {
                foreach (var (key, value) in properties)
                {
                    if (key != "{OriginalFormat}" && written.Add(key))
                    {
                        writer.WritePropertyName(key);
                        WriteValue(writer, value);
                    }
                }
            }

            writer.WriteEndObject();
        }

        textWriter.Write(Encoding.UTF8.GetString(buffer.WrittenSpan));
        textWriter.Write('\n');
    }

    /// <summary>Stops following options changes.</summary>
    public void Dispose() => _reload?.Dispose();

    #endregion

    #region Private methods

    /// <summary>
    /// The scope values written as top-level fields: the correlation ID and the caller's opaque IDs
    /// and role (system design D19). Other scopes, such as ASP.NET Core's request scope, are not.
    /// </summary>
    private static bool IsWrittenScopeKey(string key) => key is CorrelationId.LogScopeKey
        or TeamPulseAuthMiddleware.CallerIdKey
        or TeamPulseAuthMiddleware.CallerRoleKey
        or TeamPulseAuthMiddleware.CallerTeamIdKey;

    /// <summary>Writes a string field unless a field with that name was already written.</summary>
    private static void WriteString(Utf8JsonWriter writer, HashSet<string> written, string name, string value)
    {
        if (written.Add(name))
        {
            writer.WriteString(name, value);
        }
    }

    /// <summary>Writes a template property as a JSON number, boolean or string, matching its type.</summary>
    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null:
                writer.WriteNullValue();
                break;
            case string s:
                writer.WriteStringValue(s);
                break;
            case bool b:
                writer.WriteBooleanValue(b);
                break;
            case int or long or short or byte or sbyte or ushort or uint:
                writer.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                break;
            case ulong u:
                writer.WriteNumberValue(u);
                break;
            case double or float or decimal:
                writer.WriteNumberValue(Convert.ToDouble(value, CultureInfo.InvariantCulture));
                break;
            case DateTimeOffset dto:
                writer.WriteStringValue(dto.ToString("O", CultureInfo.InvariantCulture));
                break;
            case DateTime dt:
                writer.WriteStringValue(dt.ToString("O", CultureInfo.InvariantCulture));
                break;
            default:
                writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
                break;
        }
    }

    /// <summary>The snake_case shape of catalog event names.</summary>
    [GeneratedRegex("^[a-z][a-z0-9]*(_[a-z0-9]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex CountableEventName();

    #endregion
}
