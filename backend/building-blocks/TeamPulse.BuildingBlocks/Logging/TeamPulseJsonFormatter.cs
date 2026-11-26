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
using TeamPulse.BuildingBlocks.Correlation;

namespace TeamPulse.BuildingBlocks.Logging;

public sealed class TeamPulseJsonFormatterOptions : ConsoleFormatterOptions
{
    /// <summary>The service name written to every entry.</summary>
    public string Service { get; set; } = "unknown";
}

/// <summary>
/// Writes one flat JSON object per line (data-model.md section 4 <c>LogEntry</c>, research R2):
/// <c>timestamp</c>, <c>level</c>, <c>service</c>, <c>category</c> and <c>message</c>, plus
/// <c>correlationId</c>, <c>traceId</c>, <c>spanId</c>, <c>eventName</c>, <c>exception</c> and the
/// message template's properties when present. Scopes are not nested.
/// </summary>
public sealed partial class TeamPulseJsonFormatter : ConsoleFormatter, IDisposable
{
    public const string FormatterName = "teampulse-json";

    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IDisposable? _reload;
    private TeamPulseJsonFormatterOptions _options;

    public TeamPulseJsonFormatter(IOptionsMonitor<TeamPulseJsonFormatterOptions> options)
        : base(FormatterName)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.CurrentValue;
        _reload = options.OnChange(updated => _options = updated);
    }

    /// <summary>
    /// Countable events (the catalog in data-model.md section 4) use snake_case names such as
    /// <c>auth_failed</c>. Framework event names are PascalCase and aren't written as
    /// <c>eventName</c>, so metric filters only ever see catalog events.
    /// </summary>
    public static bool IsCountableEventName(string? name) => name is not null && CountableEventName().IsMatch(name);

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
                            if (pair.Key == CorrelationId.LogScopeKey && pair.Value is string id)
                            {
                                WriteString(state.Writer, state.Written, CorrelationId.LogScopeKey, id);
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

    public void Dispose() => _reload?.Dispose();

    private static void WriteString(Utf8JsonWriter writer, HashSet<string> written, string name, string value)
    {
        if (written.Add(name))
        {
            writer.WriteString(name, value);
        }
    }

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

    [GeneratedRegex("^[a-z][a-z0-9]*(_[a-z0-9]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex CountableEventName();
}
