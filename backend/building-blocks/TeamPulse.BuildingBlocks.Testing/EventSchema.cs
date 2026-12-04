using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// One JSON Schema contract: an event contract from <c>contracts/events/</c>, loaded by
/// <see cref="ContractSchema.LoadEventSchema"/> (specs/003-habits-activity-logging research R6), or
/// any other schema file, loaded by <see cref="ContractSchema.LoadJsonSchema"/> (for example the
/// notification entry, specs/007-notifications-reminders tasks T013). It checks a value against the
/// schema and exposes the <c>x-source</c>, <c>x-detail-type</c> and <c>x-schema-version</c>
/// keywords, which only event schemas carry.
/// </summary>
public sealed class EventSchema
{
    #region Constants and fields

    /// <summary>The component name the schema is wrapped under.</summary>
    internal const string ComponentName = "Event";

    /// <summary>The parsed schema.</summary>
    private readonly IOpenApiSchema _schema;

    #endregion

    #region Constructors

    /// <summary>Wraps a parsed schema.</summary>
    /// <param name="schema">The parsed schema.</param>
    /// <param name="source">The file it came from.</param>
    internal EventSchema(IOpenApiSchema schema, string source)
    {
        _schema = schema;
        Source = source;
        XSource = Keyword(schema, "x-source");
        XDetailType = Keyword(schema, "x-detail-type");
        XSchemaVersion = Keyword(schema, "x-schema-version") is { } version
            ? int.Parse(version, NumberStyles.None, CultureInfo.InvariantCulture)
            : null;
    }

    #endregion

    #region Properties

    /// <summary>The file the schema came from, named in failure messages.</summary>
    public string Source { get; }

    /// <summary>The <c>x-source</c> keyword, for example <c>teampulse.habit</c>; null for the envelope and non-event schemas.</summary>
    public string? XSource { get; }

    /// <summary>The <c>x-detail-type</c> keyword, for example <c>HabitCreated</c>; null for the envelope.</summary>
    public string? XDetailType { get; }

    /// <summary>The <c>x-schema-version</c> keyword; null for the envelope.</summary>
    public int? XSchemaVersion { get; }

    #endregion

    #region Public methods

    /// <summary>Every difference between <paramref name="value"/> and the schema; empty when it matches.</summary>
    /// <param name="value">The event's <c>data</c>, or a whole envelope for <c>envelope.schema.json</c>.</param>
    /// <returns>One message per difference, each naming its JSON path.</returns>
    public IReadOnlyList<string> Check(JsonElement value) => ContractSchema.CheckSchema(_schema, value);

    #endregion

    #region Private methods

    /// <summary>
    /// An <c>x-</c> keyword's value as text. Microsoft.OpenApi 2.13 keeps <c>x-</c> keywords of a
    /// 3.1 schema in <c>Extensions</c>; <c>UnrecognizedKeywords</c> is the fallback.
    /// </summary>
    private static string? Keyword(IOpenApiSchema schema, string name)
    {
        JsonNode? node = null;
        if (schema.Extensions?.TryGetValue(name, out var extension) == true && extension is JsonNodeExtension json)
        {
            node = json.Node;
        }
        else if (schema.UnrecognizedKeywords?.TryGetValue(name, out var keyword) == true)
        {
            node = keyword;
        }

        return node?.GetValueKind() switch
        {
            null => null,
            JsonValueKind.String => node.GetValue<string>(),
            _ => node.ToJsonString(),
        };
    }

    #endregion
}
