using System.Text.Json;
using TeamPulse.BuildingBlocks.Persistence.Outbox;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// Checks published events against their contracts (FR-026, specs/003-habits-activity-logging
/// research R15): the <c>Detail</c> against <c>envelope.schema.json</c>, its <c>data</c> against the
/// event schema whose <c>x-detail-type</c> is the entry's <c>DetailType</c>, and the entry's
/// <c>Source</c> and the envelope's <c>schemaVersion</c> against <c>x-source</c> and
/// <c>x-schema-version</c>.
/// </summary>
public static class EventAssertions
{
    #region Constants and fields

    /// <summary>The envelope schema, loaded once.</summary>
    private static readonly Lazy<EventSchema> Envelope = new(() => ContractSchema.LoadEventSchema("envelope"));

    /// <summary>Every event schema in <c>contracts/events/</c>, keyed by <c>x-detail-type</c>, loaded once.</summary>
    private static readonly Lazy<IReadOnlyDictionary<string, EventSchema>> Events = new(LoadEvents);

    #endregion

    #region Public methods

    /// <summary>The event schema whose <c>x-detail-type</c> is <paramref name="detailType"/>.</summary>
    /// <param name="detailType">The detail type, for example <c>HabitCreated</c>.</param>
    /// <returns>The schema.</returns>
    /// <exception cref="InvalidOperationException">No event schema declares that detail type.</exception>
    public static EventSchema SchemaFor(string detailType) =>
        Events.Value.TryGetValue(detailType, out var schema)
            ? schema
            : throw new InvalidOperationException($"No contracts/events schema declares x-detail-type '{detailType}'.");

    /// <summary>Asserts that <paramref name="entry"/> matches its contracts, and returns its envelope.</summary>
    /// <param name="entry">A recorded bus entry.</param>
    /// <returns>The parsed envelope, for further assertions.</returns>
    public static JsonElement AssertEventMatchesContract(BusEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        using var document = JsonDocument.Parse(entry.Detail);
        var envelope = document.RootElement.Clone();
        var schema = SchemaFor(entry.DetailType);

        var differences = Envelope.Value.Check(envelope).Select(d => $"envelope {d}").ToList();
        if (envelope.TryGetProperty("data", out var data))
        {
            differences.AddRange(schema.Check(data).Select(d => $"data {d}"));
        }

        if (entry.Source != schema.XSource)
        {
            differences.Add($"Source is '{entry.Source}', the contract's x-source is '{schema.XSource}'");
        }

        if (envelope.TryGetProperty("schemaVersion", out var version) && version.ValueKind == JsonValueKind.Number
            && version.GetInt32() != schema.XSchemaVersion)
        {
            differences.Add($"schemaVersion is {version.GetInt32()}, the contract's x-schema-version is {schema.XSchemaVersion}");
        }

        Assert.True(
            differences.Count == 0,
            $"{entry.DetailType} doesn't match its contract ({schema.Source}):\n{string.Join('\n', differences)}\nDetail: {entry.Detail}");
        return envelope;
    }

    #endregion

    #region Private methods

    /// <summary>Loads every <c>*.schema.json</c> that declares an <c>x-detail-type</c>.</summary>
    private static IReadOnlyDictionary<string, EventSchema> LoadEvents()
    {
        var folder = RepositoryPaths.Combine("contracts", "events");
        var schemas = new Dictionary<string, EventSchema>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(folder, "*.schema.json"))
        {
            var name = Path.GetFileName(file)[..^".schema.json".Length];
            // Not event schemas: the envelope, and the files that describe routing and schedules
            // (specs/007-notifications-reminders research R10).
            if (name is "envelope" or "routing" or "schedules")
            {
                continue;
            }

            var schema = ContractSchema.LoadEventSchema(name);
            if (schema.XDetailType is { } detailType)
            {
                schemas.Add(detailType, schema);
            }
        }

        return schemas;
    }

    #endregion
}
