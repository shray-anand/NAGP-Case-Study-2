using System.Globalization;
using System.Text.Json.Nodes;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Notification.Events;

namespace TeamPulse.Notification.Tests.Unit;

/// <summary>
/// Keeps the hand-written readers honest against the real schemas in <c>contracts/events/</c>
/// (research R4, FR-007): a sample built from each schema is accepted, and every sample derived to
/// break one rule is rejected with a problem that names the path and never the value.
/// </summary>
public sealed class EventReaderContractTests
{
    #region Constants and fields

    /// <summary>A value every derived string violation uses, so a leak is easy to spot.</summary>
    private const string BadText = "zz-bad-value-zz";

    /// <summary>The nine consumed schemas (data-model.md section 9).</summary>
    public static readonly TheoryData<string> ConsumedSchemas =
    [
        "habit-created",
        "habit-archived",
        "habit-completed",
        "activity-logged",
        "streak-updated",
        "badge-awarded",
        "challenge-joined",
        "challenge-progress-updated",
        "reminder-due",
    ];

    /// <summary>A sample per pattern the consumed schemas use; a new pattern needs a sample here.</summary>
    private static readonly Dictionary<string, string> PatternSamples = new(StringComparer.Ordinal)
    {
        ["^[a-z0-9-]{1,40}$"] = "first-step",
        ["^[A-Za-z0-9._-]{1,64}$"] = "test-correlation-1",
        ["^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$"] = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01",
    };

    #endregion

    #region Tests

    /// <summary>FR-007: a sample built from each consumed schema is accepted, with the event's triple.</summary>
    /// <param name="name">The schema's name.</param>
    [Theory]
    [MemberData(nameof(ConsumedSchemas))]
    public void A_sample_built_from_the_schema_is_accepted(string name)
    {
        var schema = LoadSchema(name);
        var result = EventEnvelopeReader.Read(Body(schema, ValidObject(schema)));

        Assert.True(result.Message is not null, $"{name}: rejected with {result.Problem}");
        Assert.Equal((string)schema["x-detail-type"]!, result.Message.DetailType);
    }

    /// <summary>FR-007: every derived violation of a consumed schema's <c>data</c> is rejected, naming the path, never the value.</summary>
    /// <param name="name">The schema's name.</param>
    [Theory]
    [MemberData(nameof(ConsumedSchemas))]
    public void Every_violation_of_data_is_rejected_naming_the_path(string name)
    {
        var schema = LoadSchema(name);
        var violations = Violations(schema).ToList();
        Assert.NotEmpty(violations);
        foreach (var (description, member, data) in violations)
        {
            var result = EventEnvelopeReader.Read(Body(schema, data));
            AssertRejected(result, "data", member, $"{name} {description}");
        }
    }

    /// <summary>FR-007: every derived violation of the envelope is rejected, naming the path, never the value.</summary>
    [Fact]
    public void Every_violation_of_the_envelope_is_rejected_naming_the_path()
    {
        var envelope = LoadSchema("envelope");
        var habit = LoadSchema("habit-created");
        var valid = ValidObject(envelope);
        valid["data"] = ValidObject(habit);
        Assert.NotNull(EventEnvelopeReader.Read(Wrap(habit, valid)).Message);

        foreach (var (description, member, detail) in Violations(envelope, valid))
        {
            var result = EventEnvelopeReader.Read(Wrap(habit, detail));
            AssertRejected(result, "detail", member, $"envelope {description}");
        }
    }

    /// <summary>Research R4 step 1: a body that isn't the EventBridge shape is rejected.</summary>
    [Fact]
    public void A_body_that_is_not_the_eventbridge_shape_is_rejected()
    {
        var habit = LoadSchema("habit-created");
        var detail = ValidObject(LoadSchema("envelope"));
        detail["data"] = ValidObject(habit);
        var body = JsonNode.Parse(Wrap(habit, detail))!.AsObject();

        foreach (var (description, text) in new[]
        {
            ("not JSON", "{not json"),
            ("an array", "[]"),
            ("no source", Without(body, "source")),
            ("no detail-type", Without(body, "detail-type")),
            ("no detail", Without(body, "detail")),
            ("a string detail", With(body, "detail", JsonValue.Create("text"))),
        })
        {
            var result = EventEnvelopeReader.Read(text);
            Assert.True(result.Message is null, $"{description} was accepted");
            Assert.StartsWith("body:", result.Problem, StringComparison.Ordinal);
        }
    }

    /// <summary>Research R4: an unknown detail type and a schema version other than 1 aren't accepted.</summary>
    [Fact]
    public void Unaccepted_triples_are_rejected()
    {
        var habit = LoadSchema("habit-created");
        var detail = ValidObject(LoadSchema("envelope"));
        detail["data"] = ValidObject(habit);
        var body = JsonNode.Parse(Wrap(habit, detail))!.AsObject();

        var unknown = EventEnvelopeReader.Read(With(body, "detail-type", JsonValue.Create("HabitRenamed")));
        Assert.Null(unknown.Message);
        Assert.Equal("event: this source and detail-type are not accepted", unknown.Problem);

        var wrongSource = EventEnvelopeReader.Read(With(body, "source", JsonValue.Create("teampulse.other")));
        Assert.Null(wrongSource.Message);
        Assert.Equal("event: this source and detail-type are not accepted", wrongSource.Problem);

        detail["schemaVersion"] = 2;
        var version2 = EventEnvelopeReader.Read(Wrap(habit, detail));
        Assert.Null(version2.Message);
        Assert.Equal("detail.schemaVersion: this version is not accepted", version2.Problem);
    }

    #endregion

    #region Private methods

    /// <summary>A schema file under <c>contracts/events/</c>.</summary>
    private static JsonObject LoadSchema(string name) =>
        JsonNode.Parse(File.ReadAllText(RepositoryPaths.Combine("contracts", "events", $"{name}.schema.json")))!.AsObject();

    /// <summary>A body with a valid envelope around <paramref name="data"/>.</summary>
    private static string Body(JsonObject schema, JsonObject data)
    {
        var detail = ValidObject(LoadSchema("envelope"));
        detail["data"] = data.DeepClone();
        return Wrap(schema, detail);
    }

    /// <summary>The EventBridge shape around <paramref name="detail"/>, with the schema's source and detail type.</summary>
    private static string Wrap(JsonObject schema, JsonObject detail) => new JsonObject
    {
        ["version"] = "0",
        ["id"] = Guid.NewGuid().ToString("D"),
        ["detail-type"] = (string)schema["x-detail-type"]!,
        ["source"] = (string)schema["x-source"]!,
        ["account"] = "000000000000",
        ["time"] = "2026-12-01T17:00:00Z",
        ["region"] = "us-east-1",
        ["resources"] = new JsonArray(),
        ["detail"] = detail.DeepClone(),
    }.ToJsonString();

    /// <summary>A valid object for an object schema: every declared property, valid.</summary>
    private static JsonObject ValidObject(JsonObject schema)
    {
        var result = new JsonObject();
        foreach (var (name, property) in (JsonObject)schema["properties"]!)
        {
            result[name] = ValidValue(name, property!.AsObject());
        }

        return result;
    }

    /// <summary>A valid value for a property schema.</summary>
    private static JsonNode? ValidValue(string name, JsonObject property)
    {
        if (property["oneOf"] is JsonArray branches)
        {
            return ValidValue(name, branches[0]!.AsObject());
        }

        if (property["enum"] is JsonArray values)
        {
            return values[0]!.DeepClone();
        }

        return (string?)property["type"] switch
        {
            "integer" => Math.Max((int?)property["minimum"] ?? 0, 1),
            "object" => new JsonObject(),
            "null" => null,
            "string" => (string?)property["format"] switch
            {
                "uuid" => Guid.NewGuid().ToString("D"),
                "date" => "2026-12-01",
                "date-time" => "2026-12-01T17:00:00.000Z",
                _ when property["pattern"] is { } pattern => PatternSamples.TryGetValue((string)pattern!, out var sample)
                    ? sample
                    : throw new InvalidOperationException($"{name}: add a sample for the pattern {pattern}"),
                _ => "text",
            },
            var type => throw new InvalidOperationException($"{name}: no sample for type {type}"),
        };
    }

    /// <summary>
    /// Samples that each break one rule of an object schema: a required property removed, an
    /// undeclared one added, and per property a wrong type, enum, pattern, format and bound.
    /// </summary>
    private static IEnumerable<(string Description, string Member, JsonObject Value)> Violations(
        JsonObject schema, JsonObject? valid = null)
    {
        var baseline = valid ?? ValidObject(schema);
        var required = ((JsonArray?)schema["required"] ?? new JsonArray()).Select(r => (string)r!).ToHashSet(StringComparer.Ordinal);
        foreach (var name in required)
        {
            yield return ($"required {name} removed", name, (JsonObject)JsonNode.Parse(Without(baseline, name))!);
        }

        yield return ("undeclared member added", "zzUndeclared", Changed(baseline, "zzUndeclared", "x"));

        foreach (var (name, node) in (JsonObject)schema["properties"]!)
        {
            var property = node!.AsObject();
            if (property["oneOf"] is JsonArray)
            {
                yield return ($"{name} neither branch", name, Changed(baseline, name, BadText));
                yield return ($"{name} wrong type", name, Changed(baseline, name, 5));
                continue;
            }

            switch ((string?)property["type"])
            {
                case "string":
                    yield return ($"{name} not a string", name, Changed(baseline, name, 12345));
                    break;
                case "integer":
                    yield return ($"{name} not a number", name, Changed(baseline, name, "12"));
                    yield return ($"{name} not an integer", name, Changed(baseline, name, 1.5));
                    break;
                case "object":
                    yield return ($"{name} not an object", name, Changed(baseline, name, "x"));
                    break;
            }

            if (property["enum"] is JsonArray)
            {
                yield return ($"{name} outside the enum", name, Changed(baseline, name, BadText));
            }

            if (property["pattern"] is not null)
            {
                yield return ($"{name} not matching the pattern", name, Changed(baseline, name, "ZZ NOT VALID ZZ"));
            }

            switch ((string?)property["format"])
            {
                case "uuid":
                    yield return ($"{name} not a uuid", name, Changed(baseline, name, BadText));
                    break;
                case "date":
                    yield return ($"{name} not a date", name, Changed(baseline, name, BadText));
                    yield return ($"{name} an impossible date", name, Changed(baseline, name, "2026-02-30"));
                    break;
                case "date-time":
                    yield return ($"{name} not a date-time", name, Changed(baseline, name, BadText));
                    yield return ($"{name} a date-time without an offset", name, Changed(baseline, name, "2026-12-01T17:00:00"));
                    break;
            }

            if ((int?)property["minimum"] is { } minimum)
            {
                yield return ($"{name} below the minimum", name, Changed(baseline, name, minimum - 1));
            }

            if ((int?)property["maximum"] is { } maximum)
            {
                yield return ($"{name} above the maximum", name, Changed(baseline, name, maximum + 1));
            }
        }
    }

    /// <summary>Asserts a rejection naming the path and the member, never a string value this test injected.</summary>
    private static void AssertRejected(ReadResult result, string path, string member, string what)
    {
        Assert.True(result.Message is null, $"{what}: accepted");
        var problem = result.Problem ?? string.Empty;
        Assert.True(problem.StartsWith(path, StringComparison.Ordinal), $"{what}: '{problem}' doesn't start with {path}");
        Assert.True(problem.Contains(member, StringComparison.Ordinal), $"{what}: '{problem}' doesn't name {member}");
        Assert.DoesNotContain(BadText, problem, StringComparison.Ordinal);
        Assert.DoesNotContain("ZZ NOT VALID ZZ", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("12345", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("2026-02-30", problem, StringComparison.Ordinal);
    }

    /// <summary>A copy of <paramref name="value"/> with one member set.</summary>
    private static JsonObject Changed(JsonObject value, string name, JsonNode? member)
    {
        var copy = value.DeepClone().AsObject();
        copy[name] = member;
        return copy;
    }

    /// <summary>A copy of <paramref name="value"/> without one member, as JSON.</summary>
    private static string Without(JsonObject value, string name)
    {
        var copy = value.DeepClone().AsObject();
        copy.Remove(name);
        return copy.ToJsonString();
    }

    /// <summary>A copy of <paramref name="value"/> with one member set, as JSON.</summary>
    private static string With(JsonObject value, string name, JsonNode? member) => Changed(value, name, member).ToJsonString();

    #endregion
}
