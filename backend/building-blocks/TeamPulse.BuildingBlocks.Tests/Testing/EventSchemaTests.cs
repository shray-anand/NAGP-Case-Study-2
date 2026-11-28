using System.Text.Json;
using System.Text.Json.Nodes;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Testing;

/// <summary>
/// <see cref="ContractSchema.LoadEventSchema"/> checks event data against <c>contracts/events/</c>
/// (specs/003-habits-activity-logging research R6, FR-026).
/// </summary>
public sealed class EventSchemaTests
{
    #region Constants and fields

    /// <summary>A valid <c>data</c> object per event schema file.</summary>
    private static readonly Dictionary<string, string> ValidData = new(StringComparer.Ordinal)
    {
        ["habit-created"] = """{"habitId":"0193f1a0-0000-7000-8000-000000000001","userId":"0193f1a0-0000-7000-8000-000000000002","teamId":"0193f1a0-0000-7000-8000-000000000003","activityType":"hydration","visibility":"private"}""",
        ["habit-archived"] = """{"habitId":"0193f1a0-0000-7000-8000-000000000001","userId":"0193f1a0-0000-7000-8000-000000000002","teamId":"0193f1a0-0000-7000-8000-000000000003","activityType":"sleep","visibility":"team-shared"}""",
        ["habit-completed"] = """{"habitId":"0193f1a0-0000-7000-8000-000000000001","userId":"0193f1a0-0000-7000-8000-000000000002","teamId":"0193f1a0-0000-7000-8000-000000000003","activityType":"exercise"}""",
        ["activity-logged"] = """{"activityId":"0193f1a0-0000-7000-8000-000000000004","habitId":"0193f1a0-0000-7000-8000-000000000001","userId":"0193f1a0-0000-7000-8000-000000000002","teamId":"0193f1a0-0000-7000-8000-000000000003","activityType":"mindfulness","status":"done","previousStatus":"missed","activityDate":"2026-11-28"}""",
    };

    #endregion

    #region Properties

    /// <summary>The four event schema files with their source, detail type and version.</summary>
    public static TheoryData<string, string, string> Events => new()
    {
        { "habit-created", "teampulse.habit", "HabitCreated" },
        { "habit-archived", "teampulse.habit", "HabitArchived" },
        { "habit-completed", "teampulse.habit", "HabitCompleted" },
        { "activity-logged", "teampulse.tracking", "ActivityLogged" },
    };

    #endregion

    #region Tests

    /// <summary>A valid <c>data</c> object passes, and the <c>x-</c> keywords are read from the file.</summary>
    /// <param name="file">The schema file name.</param>
    /// <param name="source">The expected <c>x-source</c>.</param>
    /// <param name="detailType">The expected <c>x-detail-type</c>.</param>
    [Theory]
    [MemberData(nameof(Events))]
    public void Valid_data_passes_and_keywords_are_read(string file, string source, string detailType)
    {
        var schema = ContractSchema.LoadEventSchema(file);

        Assert.Empty(schema.Check(Parse(ValidData[file])));
        Assert.Equal(source, schema.XSource);
        Assert.Equal(detailType, schema.XDetailType);
        Assert.Equal(1, schema.XSchemaVersion);
    }

    /// <summary>An extra property fails, because every event schema sets <c>additionalProperties: false</c> (FR-025).</summary>
    /// <param name="file">The schema file name.</param>
    /// <param name="source">Unused.</param>
    /// <param name="detailType">Unused.</param>
    [Theory]
    [MemberData(nameof(Events))]
    public void An_extra_property_fails(string file, string source, string detailType)
    {
        _ = (source, detailType);
        var data = JsonNode.Parse(ValidData[file])!.AsObject();
        data["name"] = "Drink water";

        var differences = ContractSchema.LoadEventSchema(file).Check(Parse(data.ToJsonString()));

        Assert.Contains(differences, d => d.Contains("'name'", StringComparison.Ordinal));
    }

    /// <summary>An activity type outside the canonical list fails.</summary>
    /// <param name="file">The schema file name.</param>
    /// <param name="source">Unused.</param>
    /// <param name="detailType">Unused.</param>
    [Theory]
    [MemberData(nameof(Events))]
    public void An_unknown_activity_type_fails(string file, string source, string detailType)
    {
        _ = (source, detailType);
        var data = JsonNode.Parse(ValidData[file])!.AsObject();
        data["activityType"] = "yoga";

        Assert.NotEmpty(ContractSchema.LoadEventSchema(file).Check(Parse(data.ToJsonString())));
    }

    /// <summary><c>ActivityLogged</c> accepts <c>previousStatus: null</c> for a new entry.</summary>
    [Fact]
    public void ActivityLogged_accepts_a_null_previous_status()
    {
        var data = JsonNode.Parse(ValidData["activity-logged"])!.AsObject();
        data["previousStatus"] = null;

        Assert.Empty(ContractSchema.LoadEventSchema("activity-logged").Check(Parse(data.ToJsonString())));
    }

    /// <summary><c>ActivityLogged</c> rejects an <c>activityDate</c> that isn't a real <c>YYYY-MM-DD</c> date.</summary>
    /// <param name="date">The malformed date.</param>
    [Theory]
    [InlineData("2026-1-5")]
    [InlineData("2026-02-30")]
    [InlineData("28/11/2026")]
    [InlineData("2026-11-28T00:00:00Z")]
    public void ActivityLogged_rejects_a_malformed_date(string date)
    {
        var data = JsonNode.Parse(ValidData["activity-logged"])!.AsObject();
        data["activityDate"] = date;

        Assert.NotEmpty(ContractSchema.LoadEventSchema("activity-logged").Check(Parse(data.ToJsonString())));
    }

    /// <summary>The envelope schema loads too, has no <c>x-</c> keywords, and refuses a missing <c>correlationId</c>.</summary>
    [Fact]
    public void The_envelope_schema_loads()
    {
        var envelope = ContractSchema.LoadEventSchema("envelope");
        var valid = """{"eventId":"0193f1a0-0000-7000-8000-000000000009","schemaVersion":1,"occurredAt":"2026-11-28T12:00:00Z","correlationId":"abc","data":{}}""";
        var missing = """{"eventId":"0193f1a0-0000-7000-8000-000000000009","schemaVersion":1,"occurredAt":"2026-11-28T12:00:00Z","data":{}}""";

        Assert.Null(envelope.XDetailType);
        Assert.Empty(envelope.Check(Parse(valid)));
        Assert.NotEmpty(envelope.Check(Parse(missing)));
    }

    #endregion

    #region Private methods

    /// <summary>Parses JSON text into a detached element.</summary>
    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    #endregion
}
