using System.Text.Json;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Testing;

/// <summary>
/// The response-body check against a contract's schemas (specs/002-identity research R13). One
/// passing body, then one failing case per rule, so the check can't pass vacuously.
/// </summary>
public sealed class ContractSchemaTests
{
    #region Constants and fields

    /// <summary>
    /// A sample contract that exercises every construct the checker supports (<c>$ref</c>,
    /// <c>allOf</c>, <c>oneOf</c> with null, type lists, enums, formats, arrays and
    /// <c>additionalProperties</c>), plus an <c>anyOf</c> it must report as unsupported.
    /// </summary>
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

    /// <summary>A <c>Thing</c> that matches its schema, which each failing case breaks in one way.</summary>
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

    /// <summary>The checker under test, loaded from <see cref="Yaml"/>.</summary>
    private static readonly ContractSchema Schema = ContractSchema.Parse(Yaml, "sample");

    #endregion

    #region Tests

    /// <summary>A body that satisfies every rule of its schema produces no differences (R13).</summary>
    [Fact]
    public void A_matching_body_has_no_differences()
    {
        Assert.Empty(Check(ValidThing));
    }

    /// <summary>A <c>null</c> value matches the <c>null</c> branch of a <c>oneOf</c>.</summary>
    [Fact]
    public void A_null_owner_is_allowed_by_its_oneOf_with_null()
    {
        Assert.Empty(Check(Edit(ValidThing, o => o["owner"] = null)));
    }

    /// <summary>A body matches a schema composed with <c>allOf</c>, including its <c>additionalProperties</c> map of field errors.</summary>
    [Fact]
    public void A_validation_problem_with_field_errors_matches_the_allOf()
    {
        var body = """{"type":"about:blank","title":"Bad","status":400,"errors":{"email":["Enter a valid email address."]}}""";

        Assert.Empty(Schema.Check("getThing", 400, Parse(body)));
    }

    /// <summary>A missing required property is reported by name.</summary>
    [Fact]
    public void A_missing_required_property_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o.Remove("name")), "name");
    }

    /// <summary>A property the schema does not declare is reported, so a response cannot leak extra fields unnoticed.</summary>
    [Fact]
    public void A_property_the_schema_does_not_declare_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["secret"] = "x"), "secret");
    }

    /// <summary>An undeclared property is reported even when the declared properties come from several <c>allOf</c> parts.</summary>
    [Fact]
    public void An_undeclared_property_beside_an_allOf_is_reported()
    {
        var body = """{"type":"t","title":"Bad","status":400,"errors":{},"stack":"..."}""";

        Assert.Contains(Schema.Check("getThing", 400, Parse(body)), d => d.Contains("stack", StringComparison.Ordinal));
    }

    /// <summary>A value inside <c>additionalProperties</c> is checked against that schema and reported at its path.</summary>
    [Fact]
    public void A_wrong_type_inside_additionalProperties_is_reported()
    {
        var body = """{"type":"t","title":"Bad","status":400,"errors":{"email":"not an array"}}""";

        Assert.Contains(Schema.Check("getThing", 400, Parse(body)), d => d.Contains("errors.email", StringComparison.Ordinal));
    }

    /// <summary>A value of the wrong JSON type is reported, including a fractional number where an integer is declared.</summary>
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

    /// <summary>An array item of the wrong type is reported at its index.</summary>
    [Fact]
    public void A_wrong_item_type_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["tags"] = System.Text.Json.Nodes.JsonNode.Parse("[\"x\", 1]")), "tags[1]");
    }

    /// <summary><c>null</c> is reported where the schema does not allow it.</summary>
    [Fact]
    public void Null_where_the_schema_does_not_allow_it_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["name"] = null), "name");
    }

    /// <summary>A value outside the declared <c>enum</c>, reached through a <c>$ref</c>, is reported.</summary>
    [Fact]
    public void A_value_outside_the_enum_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["kind"] = "medium"), "kind");
    }

    /// <summary>A string that is not a valid <c>uuid</c> is reported.</summary>
    [Fact]
    public void A_malformed_uuid_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["id"] = "not-a-uuid"), "id");
    }

    /// <summary>A malformed <c>uuid</c> inside a <c>oneOf</c> branch that refers to another schema is reported at the outer property.</summary>
    [Fact]
    public void A_malformed_uuid_inside_a_referenced_schema_is_reported()
    {
        AssertReports(Edit(ValidThing, o => o["owner"] = System.Text.Json.Nodes.JsonNode.Parse("""{"id":"x"}""")), "owner");
    }

    /// <summary>A <c>date-time</c> without a time or an offset, or in another layout, is reported as invalid RFC 3339.</summary>
    [Theory]
    [InlineData("2026-11-26")]
    [InlineData("26/11/2026 10:15")]
    [InlineData("2026-11-26T10:15:30")]
    public void A_malformed_date_time_is_reported(string value)
    {
        AssertReports(Edit(ValidThing, o => o["createdAt"] = value), "createdAt");
    }

    /// <summary>A list of types accepts each listed type and reports any other.</summary>
    [Fact]
    public void A_type_list_allows_each_listed_type_and_nothing_else()
    {
        Assert.Empty(Check(Edit(ValidThing, o => o["note"] = "text")));
        AssertReports(Edit(ValidThing, o => o["note"] = 5), "note");
    }

    /// <summary>A schema construct the checker does not support is reported, so a gap in the checker never passes silently (R13).</summary>
    [Fact]
    public void An_unsupported_construct_fails_instead_of_passing_silently()
    {
        var differences = Schema.Check("getOdd", 200, Parse("\"x\""));

        Assert.Contains(differences, d => d.Contains("unsupported", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Checking against an operation or status the contract does not declare throws instead of passing.</summary>
    [Fact]
    public void An_unknown_operation_or_status_fails()
    {
        Assert.Throws<InvalidOperationException>(() => Schema.Check("nope", 200, Parse("{}")));
        Assert.Throws<InvalidOperationException>(() => Schema.Check("getThing", 404, Parse("{}")));
    }

    /// <summary>Checking a body against a response that declares no body schema throws instead of passing.</summary>
    [Fact]
    public void A_response_without_a_body_schema_fails_when_called_with_a_body()
    {
        Assert.Throws<InvalidOperationException>(() => Schema.Check("getThing", 204, Parse("{}")));
    }

    /// <summary>
    /// A boolean <c>const</c> picks a <c>oneOf</c> branch, as Insight's shown and withheld figures do
    /// (<c>withheld: false</c> with figures, <c>withheld: true</c> without): each value matches its own
    /// branch only.
    /// </summary>
    [Fact]
    public void A_boolean_const_selects_its_oneOf_branch()
    {
        var figures = ContractSchema.Parse(
            """
            openapi: 3.1.1
            info: { title: Figures, version: 1.0.0 }
            paths:
              /figure:
                get:
                  operationId: getFigure
                  responses:
                    '200':
                      description: ok
                      content:
                        application/json:
                          schema:
                            oneOf:
                              - type: object
                                required: [withheld, done]
                                additionalProperties: false
                                properties:
                                  withheld: { type: boolean, const: false }
                                  done: { type: integer }
                              - type: object
                                required: [withheld]
                                additionalProperties: false
                                properties:
                                  withheld: { type: boolean, const: true }
            """,
            "figures");

        Assert.Empty(figures.Check("getFigure", 200, Parse("""{"withheld":false,"done":3}""")));
        Assert.Empty(figures.Check("getFigure", 200, Parse("""{"withheld":true}""")));
        Assert.NotEmpty(figures.Check("getFigure", 200, Parse("""{"withheld":true,"done":3}""")));
        Assert.NotEmpty(figures.Check("getFigure", 200, Parse("""{"withheld":false}""")));
    }

    /// <summary>The real <c>contracts/openapi/identity.yaml</c> loads, and a well-formed sign-in response matches it.</summary>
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

    #endregion

    #region Private methods

    /// <summary>The differences between a body and the <c>getThing</c> 200 schema.</summary>
    private static IReadOnlyList<string> Check(string body) => Schema.Check("getThing", 200, Parse(body));

    /// <summary>Asserts that the body has a difference mentioning <paramref name="where"/>, listing all differences if not.</summary>
    private static void AssertReports(string body, string where)
    {
        var differences = Check(body);
        Assert.True(
            differences.Any(d => d.Contains(where, StringComparison.Ordinal)),
            $"Expected a difference at '{where}', got: [{string.Join("; ", differences)}]");
    }

    /// <summary>Parses JSON text into an element that outlives its document.</summary>
    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    /// <summary>A copy of a JSON object with one change applied, to break a valid body in exactly one way.</summary>
    private static string Edit(string json, Action<System.Text.Json.Nodes.JsonObject> edit)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        edit(node);
        return node.ToJsonString();
    }

    #endregion
}
