using System.Text.Json;
using TeamPulse.BuildingBlocks.Contracts;

namespace TeamPulse.BuildingBlocks.Tests.Contracts;

/// <summary>The envelope's JSON shape (system design D17, <c>contracts/events/envelope.schema.json</c>).</summary>
public sealed class EventEnvelopeTests
{
    #region Constants and fields

    /// <summary>The web defaults the outbox serialises with.</summary>
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    #endregion

    #region Tests

    /// <summary>The envelope serialises with exactly the schema's properties, camelCase.</summary>
    [Fact]
    public void Serialises_with_exactly_the_schema_properties()
    {
        var envelope = new EventEnvelope<Payload>(
            Guid.CreateVersion7(), 1, DateTimeOffset.UtcNow, "corr-1", "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01", new Payload("a", null));

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(envelope, Web));
        var names = json.RootElement.EnumerateObject().Select(p => p.Name).ToList();

        Assert.Equal(["eventId", "schemaVersion", "occurredAt", "correlationId", "traceparent", "data"], names);
    }

    /// <summary><c>traceparent</c> is left out when there was no trace, because the schema doesn't allow null.</summary>
    [Fact]
    public void Omits_traceparent_when_null()
    {
        var envelope = new EventEnvelope<Payload>(Guid.CreateVersion7(), 1, DateTimeOffset.UtcNow, "corr-1", null, new Payload("a", "b"));

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(envelope, Web));

        Assert.False(json.RootElement.TryGetProperty("traceparent", out _));
    }

    /// <summary>A null inside <c>data</c> is written, so required nullable fields such as <c>previousStatus</c> are present.</summary>
    [Fact]
    public void Writes_nulls_inside_data()
    {
        var envelope = new EventEnvelope<Payload>(Guid.CreateVersion7(), 1, DateTimeOffset.UtcNow, "corr-1", null, new Payload("a", null));

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(envelope, Web));
        var data = json.RootElement.GetProperty("data");

        Assert.Equal(JsonValueKind.Null, data.GetProperty("previousStatus").ValueKind);
        Assert.Equal("a", data.GetProperty("status").GetString());
    }

    #endregion

    #region Nested types

    /// <summary>A payload with a nullable field, like <c>ActivityLogged</c>.</summary>
    /// <param name="Status">A required value.</param>
    /// <param name="PreviousStatus">A nullable value that must still be written.</param>
    private sealed record Payload(string Status, string? PreviousStatus);

    #endregion
}
