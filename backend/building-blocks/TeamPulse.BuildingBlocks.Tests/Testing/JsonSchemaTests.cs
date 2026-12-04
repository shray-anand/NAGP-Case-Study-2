using System.Text.Json;
using System.Text.Json.Nodes;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Testing;

/// <summary>
/// <see cref="ContractSchema.LoadJsonSchema"/> checks values against JSON Schema files outside
/// <c>contracts/events/</c>, here the notification entry (specs/007-notifications-reminders tasks
/// T006, T013): <c>$defs</c> references resolve, <c>const</c>, <c>minimum</c>, <c>maximum</c>,
/// <c>minItems</c> and <c>maxLength</c> are enforced, <c>oneOf</c> branches refine the properties
/// beside them, and a keyword the checker doesn't enforce stops the load.
/// </summary>
public sealed class JsonSchemaTests
{
    #region Constants and fields

    /// <summary>A member's identifier.</summary>
    private const string UserId = "0193f1a0-0000-7000-8000-000000000002";

    /// <summary>A habit's identifier.</summary>
    private const string HabitId = "0193f1a0-0000-7000-8000-000000000001";

    /// <summary>A challenge's identifier.</summary>
    private const string ChallengeId = "0193f1a0-0000-7000-8000-000000000005";

    /// <summary>A team's identifier.</summary>
    private const string TeamId = "0193f1a0-0000-7000-8000-000000000003";

    /// <summary>The entry schema, loaded once.</summary>
    private static readonly Lazy<EventSchema> Entry = new(() =>
        ContractSchema.LoadJsonSchema("contracts", "notifications", "notification-entry.schema.json"));

    #endregion

    #region Properties

    /// <summary>One valid entry per kind.</summary>
    public static TheoryData<string> ValidEntries => new()
    {
        Reminder().ToJsonString(),
        Build("streak-milestone", $"streak-milestone:{HabitId}:7", new JsonObject
        {
            ["habitId"] = HabitId, ["milestone"] = 7, ["activityType"] = "exercise",
        }).ToJsonString(),
        Build("badge-awarded", $"badge-awarded:{UserId}:first-step", new JsonObject { ["badgeId"] = "first-step" }).ToJsonString(),
        Build("challenge-joined", $"challenge-joined:{UserId}:{ChallengeId}", new JsonObject
        {
            ["challengeId"] = ChallengeId, ["activityType"] = "sleep", ["startDate"] = "2026-12-01",
            ["endDate"] = "2026-12-31", ["target"] = 10,
        }).ToJsonString(),
        TeamMilestone().ToJsonString(),
    };

    #endregion

    #region Tests

    /// <summary>The entry schema loads, with its <c>$defs</c> reference resolved, and a valid entry of each kind passes.</summary>
    /// <param name="json">The entry.</param>
    [Theory]
    [MemberData(nameof(ValidEntries))]
    public void A_valid_entry_of_each_kind_passes(string json)
    {
        Assert.Empty(Entry.Value.Check(Parse(json)));
    }

    /// <summary>An activity type outside the <c>$defs</c> list fails, so the reference is followed, not ignored.</summary>
    [Fact]
    public void A_defs_reference_is_enforced()
    {
        var entry = Reminder();
        entry["details"]!["openHabits"]![0]!["activityType"] = "juggling-secret";

        AssertFails(entry, "$.details.openHabits[0].activityType", "is not one of", "juggling-secret");
    }

    /// <summary>A wrong <c>const</c> fails: here <c>schemaVersion</c> 2.</summary>
    [Fact]
    public void A_wrong_const_fails()
    {
        var entry = Reminder();
        entry["schemaVersion"] = 2;

        AssertFails(entry, "$.schemaVersion", "const");
    }

    /// <summary>A number below <c>minimum</c> fails: a team message for 2 participants.</summary>
    [Fact]
    public void A_number_below_minimum_fails()
    {
        var entry = TeamMilestone();
        entry["details"]!["participants"] = 2;

        AssertFails(entry, "$.details.participants", "minimum 3");
    }

    /// <summary>A number above <c>maximum</c> fails: 101 percent.</summary>
    [Fact]
    public void A_number_above_maximum_fails()
    {
        var entry = TeamMilestone();
        entry["details"]!["percentComplete"] = 101;

        AssertFails(entry, "$.details.percentComplete", "maximum 100");
    }

    /// <summary>An array below <c>minItems</c> fails: a reminder with no open habit.</summary>
    [Fact]
    public void An_array_below_minItems_fails()
    {
        var entry = Reminder();
        entry["details"]!["openHabits"] = new JsonArray();

        AssertFails(entry, "$.details.openHabits", "fewer than 1");
    }

    /// <summary>A string above <c>maxLength</c> fails, and the message doesn't repeat the string.</summary>
    [Fact]
    public void A_string_above_maxLength_fails()
    {
        var entry = Reminder();
        var tooLong = "reminder:" + new string('a', 160);
        entry["notificationId"] = tooLong;

        var differences = Entry.Value.Check(Parse(entry.ToJsonString()));

        Assert.Contains(differences, d => d.Contains("$.notificationId", StringComparison.Ordinal) && d.Contains("longer than 160", StringComparison.Ordinal));
        Assert.DoesNotContain(differences, d => d.Contains(tooLong, StringComparison.Ordinal));
    }

    /// <summary>An entry matching no <c>oneOf</c> branch fails: a reminder's details under the badge kind.</summary>
    [Fact]
    public void An_entry_matching_no_branch_fails()
    {
        var entry = Reminder();
        entry["kind"] = "badge-awarded";

        var differences = Entry.Value.Check(Parse(entry.ToJsonString()));

        Assert.Contains(differences, d => d.Contains("matches none of the oneOf branches", StringComparison.Ordinal));
        Assert.DoesNotContain(differences, d => d.Contains(UserId, StringComparison.Ordinal));
    }

    /// <summary>A value matching two <c>oneOf</c> branches fails.</summary>
    [Fact]
    public void A_value_matching_two_branches_fails()
    {
        var path = WriteSchema("""
            {
              "type": "object",
              "oneOf": [
                { "properties": { "n": { "minimum": 1 } } },
                { "properties": { "n": { "maximum": 10 } } }
              ]
            }
            """);
        try
        {
            var differences = ContractSchema.LoadJsonSchema(path).Check(Parse("""{"n":5}"""));

            Assert.Contains(differences, d => d.Contains("matches 2 oneOf branches", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A property neither the entry nor its kind's branch declares fails, naming the property, not its value.</summary>
    [Fact]
    public void An_undeclared_property_fails()
    {
        var entry = Reminder();
        entry["habitName"] = "Morning run secret";
        entry["details"]!["note"] = "Drink water secret";

        var differences = Entry.Value.Check(Parse(entry.ToJsonString()));

        Assert.Contains(differences, d => d.Contains("'habitName'", StringComparison.Ordinal));
        Assert.Contains(differences, d => d.Contains("'note'", StringComparison.Ordinal));
        Assert.DoesNotContain(differences, d => d.Contains("secret", StringComparison.Ordinal));
    }

    /// <summary>A schema using a validation keyword the checker doesn't enforce fails to load, naming the keyword.</summary>
    [Fact]
    public void An_unsupported_keyword_stops_the_load()
    {
        var path = WriteSchema("""
            { "type": "object", "properties": { "tags": { "type": "array", "uniqueItems": true } } }
            """);
        try
        {
            var error = Assert.Throws<InvalidOperationException>(() => ContractSchema.LoadJsonSchema(path));

            Assert.Contains("'uniqueItems'", error.Message, StringComparison.Ordinal);
            Assert.Contains("#/properties/tags", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Annotations (<c>title</c>, <c>description</c>, <c>$comment</c>, <c>x-</c> extensions) don't stop the load.</summary>
    [Fact]
    public void Annotations_are_allowed()
    {
        var path = WriteSchema("""
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "title": "t", "description": "d", "$comment": "c", "x-owner": "notification",
              "type": "object", "properties": { "a": { "type": "string", "description": "a" } }
            }
            """);
        try
        {
            Assert.Empty(ContractSchema.LoadJsonSchema(path).Check(Parse("""{"a":"x"}""")));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Every event schema still loads under the stricter loader, so <c>EventAssertions</c> keeps working.</summary>
    [Fact]
    public void Every_event_schema_still_loads()
    {
        var names = Directory.EnumerateFiles(RepositoryPaths.Combine("contracts", "events"), "*.schema.json")
            .Select(f => Path.GetFileName(f)[..^".schema.json".Length])
            .Where(n => n is not "routing" and not "schedules")
            .ToList();

        Assert.NotEmpty(names);
        Assert.All(names, name => ContractSchema.LoadEventSchema(name));
    }

    #endregion

    #region Private methods

    /// <summary>An entry with the given kind, identity and details, and valid common fields.</summary>
    private static JsonObject Build(string kind, string notificationId, JsonObject details) => new()
    {
        ["schemaVersion"] = 1,
        ["notificationId"] = notificationId,
        ["kind"] = kind,
        ["userId"] = UserId,
        ["about"] = "2026-12-04",
        ["details"] = details,
        ["deliveredAt"] = "2026-12-04T17:00:01.123Z",
        ["eventId"] = "0193f1a0-0000-7000-8000-000000000009",
        ["correlationId"] = "smoke-notifications-1",
        ["traceId"] = "0af7651916cd43dd8448eb211c80319c",
    };

    /// <summary>A valid reminder entry.</summary>
    private static JsonObject Reminder() => Build("reminder", $"reminder:{UserId}:2026-12-04", new JsonObject
    {
        ["openHabits"] = new JsonArray(new JsonObject { ["habitId"] = HabitId, ["activityType"] = "hydration" }),
    });

    /// <summary>A valid team milestone entry.</summary>
    private static JsonObject TeamMilestone() => Build("team-milestone", $"team-milestone:{UserId}:{ChallengeId}:50", new JsonObject
    {
        ["challengeId"] = ChallengeId, ["teamId"] = TeamId, ["milestone"] = 50, ["percentComplete"] = 62, ["participants"] = 3,
    });

    /// <summary>
    /// Asserts a difference naming <paramref name="path"/> and <paramref name="rule"/> (also when
    /// reported inside a <c>oneOf</c> branch), and, when given, that no difference contains <paramref name="value"/>.
    /// </summary>
    private static void AssertFails(JsonObject entry, string path, string rule, string? value = null)
    {
        var differences = Entry.Value.Check(Parse(entry.ToJsonString()));
        Assert.Contains(differences, d => d.Contains(path + ":", StringComparison.Ordinal) && d.Contains(rule, StringComparison.Ordinal));
        if (value is not null)
        {
            Assert.DoesNotContain(differences, d => d.Contains(value, StringComparison.Ordinal));
        }
    }

    /// <summary>Writes a schema to a temporary file and returns its absolute path.</summary>
    private static string WriteSchema(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), $"schema-{Guid.NewGuid():N}.schema.json");
        File.WriteAllText(path, json);
        return path;
    }

    /// <summary>Parses JSON text into a detached element.</summary>
    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    #endregion
}
