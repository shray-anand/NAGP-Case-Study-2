using System.Text.Json;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Testing;

/// <summary>
/// The response-body check against a contract's schemas (specs/002-identity research R13). One
/// passing body, then one failing case per rule, so the check can't pass vacuously.
/// </summary>
public sealed class ContractSchemaTests
{
    private const string Yaml = """
        openapi: 3.1.1
        info: { title: Sample, version: 1.0.0 }
        paths:
          /things:
            get:
              operationId: getThing
              responses:
                '200':
                  description: ok
                  content:
                    application/json:
                      schema: { $ref: '#/components/schemas/Thing' }
                '400':
                  description: bad
                  content:
                    application/problem+json:
                      schema: { $ref: '#/components/schemas/ValidationProblem' }
                '204':
                  description: nothing
          /odd:
            get:
              operationId: getOdd
              responses:
                '200':
                  description: ok
                  content:
                    application/json:
                      schema:
                        anyOf:
                          - type: string
                          - type: integer
        components:
          schemas:
            Kind:
              type: string
              enum: [small, large]
            Ref:
              type: object
              required: [id]
              properties:
                id: { type: string, format: uuid }
            Thing:
              type: object
              required: [id, name, count, kind, owner, createdAt, tags]
              properties:
                id: { type: string, format: uuid }
                name: { type: string }
                count: { type: integer }
                ratio: { type: number }
                flag: { type: boolean }
                kind: { $ref: '#/components/schemas/Kind' }
                owner:
                  oneOf:
                    - $ref: '#/components/schemas/Ref'
                    - type: 'null'
                note: { type: [string, 'null'] }
                createdAt: { type: string, format: date-time }
                tags:
                  type: array
                  items: { type: string }
            Problem:
              type: object
              required: [type, title, status]
              properties:
                type: { type: string }
                title: { type: string }
                status: { type: integer }
            ValidationProblem:
              allOf:
                - $ref: '#/components/schemas/Problem'
                - type: object
                  required: [errors]
                  properties:
                    errors:
                      type: object
                      additionalProperties:
                        type: array
                        items: { type: string }
        """;

    private const string ValidThing = """
        {
          "id": "0192f0c1-7a3b-7c4d-8e5f-0123456789ab",
          "name": "a",
          "count": 3,
          "ratio": 0.5,
          "flag": true,
          "kind": "small",
          "owner": { "id": "0192f0c1-7a3b-7c4d-8e5f-0123456789ac" },
          "note": null,
          "createdAt": "2026-11-26T10:15:30.123Z",
          "tags": ["x", "y"]
        }
        """;

    private static readonly ContractSchema Schema = ContractSchema.Parse(Yaml, "sample");

    [Fact]
    public void A_matching_body_has_no_differences()
    {
        Assert.Empty(Check(ValidThing));
    }

    [Fact]
    public void A_null_owner_is_allowed_by_its_oneOf_with_null()
    {
        Assert.Empty(Check(Edit(ValidThing, o => o["owner"] = null)));
    }

    [Fact]
    public void A_validation_problem_with_field_errors_matches_the_allOf()
    {
        var body = """{"type":"about:blank","title":"Bad","status":400,"errors":{"email":["Enter a valid email address."]}}""";

        Assert.Empty(Schema.Check("getThing", 400, Parse(body)));
    }

    [Fact]
    public void A_missing_required_property_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o.Remove("name")), "name");
    }

    [Fact]
    public void A_property_the_schema_does_not_declare_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["secret"] = "x"), "secret");
    }

    [Fact]
    public void An_undeclared_property_beside_an_allOf_is_reported()
    {
        var body = """{"type":"t","title":"Bad","status":400,"errors":{},"stack":"..."}""";

        Assert.Contains(Schema.Check("getThing", 400, Parse(body)), d => d.Contains("stack", StringComparison.Ordinal));
    }

    [Fact]
    public void A_wrong_type_inside_additionalProperties_is_reported()
    {
        var body = """{"type":"t","title":"Bad","status":400,"errors":{"email":"not an array"}}""";

        Assert.Contains(Schema.Check("getThing", 400, Parse(body)), d => d.Contains("errors.email", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("name", "42")]
    [InlineData("count", "\"3\"")]
    [InlineData("count", "1.5")]
    [InlineData("ratio", "\"half\"")]
    [InlineData("flag", "\"yes\"")]
    [InlineData("tags", "{}")]
    public void A_wrong_json_type_is_reported(string property, string json)
    {
        AssertReports(Edit(ValidThing, o => o[property] = System.Text.Json.Nodes.JsonNode.Parse(json)), property);
    }

    [Fact]
    public void A_wrong_item_type_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["tags"] = System.Text.Json.Nodes.JsonNode.Parse("[\"x\", 1]")), "tags[1]");
    }

    [Fact]
    public void Null_where_the_schema_does_not_allow_it_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["name"] = null), "name");
    }

    [Fact]
    public void A_value_outside_the_enum_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["kind"] = "medium"), "kind");
    }

    [Fact]
    public void A_malformed_uuid_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["id"] = "not-a-uuid"), "id");
    }

    [Fact]
    public void A_malformed_uuid_inside_a_referenced_schema_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["owner"] = System.Text.Json.Nodes.JsonNode.Parse("""{"id":"x"}""")), "owner");
    }

    [Theory]
    [InlineData("2026-11-26")]
    [InlineData("26/11/2026 10:15")]
    [InlineData("2026-11-26T10:15:30")]
    public void A_malformed_date_time_is_reported(string value)
    {
        AssertReports(Edit(ValidThing, o => o["createdAt"] = value), "createdAt");
    }

    [Fact]
    public void A_type_list_allows_each_listed_type_and_nothing_else()
    {
        Assert.Empty(Check(Edit(ValidThing, o => o["note"] = "text")));
        AssertReports(Edit(ValidThing, o => o["note"] = 5), "note");
    }

    [Fact]
    public void An_unsupported_construct_fails_instead_of_passing_silently()
    {
        var differences = Schema.Check("getOdd", 200, Parse("\"x\""));

        Assert.Contains(differences, d => d.Contains("unsupported", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void An_unknown_operation_or_status_fails()
    {
        Assert.Throws<InvalidOperationException>(() => Schema.Check("nope", 200, Parse("{}")));
        Assert.Throws<InvalidOperationException>(() => Schema.Check("getThing", 404, Parse("{}")));
    }

    [Fact]
    public void A_response_without_a_body_schema_fails_when_called_with_a_body()
    {
        Assert.Throws<InvalidOperationException>(() => Schema.Check("getThing", 204, Parse("{}")));
    }

    [Fact]
    public void The_real_identity_contract_loads()
    {
        var identity = ContractSchema.Load("identity");

        var differences = identity.Check(
            "signIn",
            200,
            Parse("""{"accessToken":"a.b.c","tokenType":"Bearer","expiresAt":"2026-11-26T10:15:30Z"}"""));

        Assert.Empty(differences);
    }

    private static IReadOnlyList<string> Check(string body) => Schema.Check("getThing", 200, Parse(body));

    private static void AssertReports(string body, string where)
    {
        var differences = Check(body);
        Assert.True(
            differences.Any(d => d.Contains(where, StringComparison.Ordinal)),
            $"Expected a difference at '{where}', got: [{string.Join("; ", differences)}]");
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static string Edit(string json, Action<System.Text.Json.Nodes.JsonObject> edit)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        edit(node);
        return node.ToJsonString();
    }
}
