using System.Text.Json;
using System.Text.RegularExpressions;

namespace TeamPulse.Notification.Events;

/// <summary>
/// Checks a queue message body in the order of contracts/notification-delivery.md (research R4):
/// the EventBridge shape, the envelope (<c>envelope.schema.json</c>), the accepted triple
/// (<see cref="EventCatalog"/>), then the event's <c>data</c>. Any failure is a never-retry failure.
/// </summary>
public static partial class EventEnvelopeReader
{
    #region Public methods

    /// <summary>Reads <paramref name="body"/>.</summary>
    /// <param name="body">The SQS message body: an EventBridge event as JSON.</param>
    /// <returns>The accepted message, or the first problem.</returns>
    public static ReadResult Read(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return ReadResult.Rejected("body: is not JSON");
        }

        using (document)
        {
            return Read(document.RootElement);
        }
    }

    #endregion

    #region Private methods

    /// <summary>Checks the parsed body.</summary>
    private static ReadResult Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return ReadResult.Rejected("body: is not an object");
        }

        if (!TryString(root, "source", out var source))
        {
            return ReadResult.Rejected("body: required string property 'source' is missing");
        }

        if (!TryString(root, "detail-type", out var detailType))
        {
            return ReadResult.Rejected("body: required string property 'detail-type' is missing");
        }

        if (!root.TryGetProperty("detail", out var detail) || detail.ValueKind != JsonValueKind.Object)
        {
            return ReadResult.Rejected("body: required object property 'detail' is missing", detailType);
        }

        // The correlation ID is kept for the event_rejected log only when it is well-formed.
        var correlationId = detail.TryGetProperty("correlationId", out var c) && c.ValueKind == JsonValueKind.String
            && CorrelationIdPattern().IsMatch(c.GetString()!) ? c.GetString() : null;

        var envelope = new StrictObject(detail, "detail");
        var eventId = envelope.Uuid("eventId");
        var schemaVersion = envelope.Integer("schemaVersion", 1);
        var occurredAt = envelope.DateTime("occurredAt");
        var checkedCorrelationId = envelope.Pattern("correlationId", CorrelationIdPattern());
        var traceparent = envelope.OptionalPattern("traceparent", TraceparentPattern());
        var data = envelope.Object("data");
        envelope.RejectUndeclared();
        if (envelope.FirstProblem is { } envelopeProblem)
        {
            return ReadResult.Rejected(envelopeProblem, detailType, correlationId);
        }

        var typed = EventCatalog.ReadData(source, detailType, schemaVersion, data!.Value, out var problem);
        if (typed is null)
        {
            return ReadResult.Rejected(problem ?? "data: is not valid", detailType, correlationId);
        }

        return ReadResult.Accepted(new EventMessage(
            source, detailType, eventId, schemaVersion, occurredAt, checkedCorrelationId, traceparent, typed));
    }

    /// <summary>Reads a string member of the EventBridge event.</summary>
    private static bool TryString(JsonElement root, string name, out string value)
    {
        value = string.Empty;
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = element.GetString()!;
        return value.Length > 0;
    }

    /// <summary>The envelope's pattern for <c>correlationId</c>.</summary>
    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex CorrelationIdPattern();

    /// <summary>The envelope's pattern for <c>traceparent</c> (W3C trace context, version 00).</summary>
    [GeneratedRegex("^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex TraceparentPattern();

    #endregion
}
