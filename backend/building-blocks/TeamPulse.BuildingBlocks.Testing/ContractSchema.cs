using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// Checks a response body against the schema its contract declares for that operation and status
/// (specs/002-identity research R13). The contract comparer checks paths, operations, status codes
/// and security, but not bodies; this closes that gap without a JSON Schema validator package.
/// </summary>
/// <remarks>
/// It checks required properties, undeclared properties (unless the schema has
/// <c>additionalProperties</c>), JSON types, <c>null</c>, <c>enum</c>, <c>pattern</c>, and the
/// <c>uuid</c>, <c>date</c>, <c>date-time</c> and <c>uri-reference</c> formats. It resolves <c>$ref</c>,
/// <c>allOf</c>, <c>oneOf</c> (including <c>oneOf</c> with <c>null</c>), type lists, <c>items</c>
/// and <c>additionalProperties</c>. Any other composition keyword is reported as unsupported, so a
/// gap in the checker can't pass silently.
/// </remarks>
public sealed partial class ContractSchema
{
    #region Constants and fields

    /// <summary>The parsed contract that response bodies are checked against.</summary>
    private readonly OpenApiDocument _document;

    /// <summary>Where the contract came from, named in error messages.</summary>
    private readonly string _source;

    #endregion

    #region Constructors

    /// <summary>Wraps a contract that <see cref="Parse"/> has already validated.</summary>
    private ContractSchema(OpenApiDocument document, string source)
    {
        _document = document;
        _source = source;
    }

    #endregion

    #region Public methods

    /// <summary>Loads <c>contracts/openapi/&lt;serviceName&gt;.yaml</c>.</summary>
    /// <param name="serviceName">The service name, which is also the contract's file name, for example <c>identity</c>.</param>
    /// <returns>The parsed contract.</returns>
    /// <exception cref="InvalidOperationException">The file is not a valid OpenAPI document.</exception>
    public static ContractSchema Load(string serviceName)
    {
        var path = RepositoryPaths.Combine("contracts", "openapi", $"{serviceName}.yaml");
        return Parse(File.ReadAllText(path), path);
    }

    /// <summary>Parses a contract from YAML text.</summary>
    /// <param name="yaml">The OpenAPI document as YAML.</param>
    /// <param name="source">Where the text came from, named in error messages.</param>
    /// <returns>The parsed contract.</returns>
    /// <exception cref="InvalidOperationException">The text is not a valid OpenAPI document.</exception>
    public static ContractSchema Parse(string yaml, string source)
    {
        var settings = new OpenApiReaderSettings();
        settings.AddYamlReader();
        var result = OpenApiDocument.Parse(yaml, "yaml", settings);
        var errors = result.Diagnostic?.Errors ?? [];
        if (result.Document is null || errors.Count > 0)
        {
            throw new InvalidOperationException(
                $"{source} is not a valid OpenAPI document: {string.Join("; ", errors.Select(e => e.Message))}");
        }

        return new ContractSchema(result.Document, source);
    }

    /// <summary>
    /// Every difference between <paramref name="body"/> and the schema of
    /// <paramref name="operationId"/>'s <paramref name="statusCode"/> response; empty when it
    /// matches.
    /// </summary>
    /// <param name="operationId">The operation's <c>operationId</c> in the contract.</param>
    /// <param name="statusCode">The response status code whose schema applies.</param>
    /// <param name="body">The response body.</param>
    /// <returns>One message per difference, each naming its JSON path; empty when the body matches.</returns>
    /// <exception cref="InvalidOperationException">The contract has no such operation, response or
    /// body schema.</exception>
    public IReadOnlyList<string> Check(string operationId, int statusCode, JsonElement body)
    {
        var operation = (_document.Paths ?? [])
            .SelectMany(p => p.Value.Operations ?? [])
            .Select(o => o.Value)
            .FirstOrDefault(o => o.OperationId == operationId)
            ?? throw new InvalidOperationException($"{_source} has no operation '{operationId}'.");

        var status = statusCode.ToString(CultureInfo.InvariantCulture);
        if (operation.Responses is null || !operation.Responses.TryGetValue(status, out var response))
        {
            throw new InvalidOperationException($"{_source}: '{operationId}' declares no {status} response.");
        }

        var schema = response.Content?.Values.FirstOrDefault()?.Schema
            ?? throw new InvalidOperationException($"{_source}: the {status} response of '{operationId}' has no body schema.");

        return CheckSchema(schema, body);
    }

    /// <summary>
    /// Loads <c>contracts/events/&lt;name&gt;.schema.json</c> (specs/003-habits-activity-logging
    /// research R6). The JSON Schema file is wrapped into an in-memory OpenAPI 3.1 document under
    /// <c>components/schemas</c>, because OpenAPI 3.1 schemas are JSON Schema 2020-12, so the same
    /// checker applies.
    /// </summary>
    /// <param name="name">The file name without <c>.schema.json</c>, for example <c>habit-created</c> or <c>envelope</c>.</param>
    /// <returns>The event schema.</returns>
    /// <exception cref="InvalidOperationException">The file doesn't wrap into a valid OpenAPI document.</exception>
    public static EventSchema LoadEventSchema(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var path = RepositoryPaths.Combine("contracts", "events", $"{name}.schema.json");
        var schema = JsonNode.Parse(File.ReadAllText(path))?.AsObject()
            ?? throw new InvalidOperationException($"{path} is not a JSON object.");

        // $schema and $id identify the standalone file; inside the wrapper they would only add a
        // second base URI.
        schema.Remove("$schema");
        schema.Remove("$id");
        var wrapper = new JsonObject
        {
            ["openapi"] = "3.1.1",
            ["info"] = new JsonObject { ["title"] = name, ["version"] = "1" },
            ["paths"] = new JsonObject(),
            ["components"] = new JsonObject { ["schemas"] = new JsonObject { [EventSchema.ComponentName] = schema } },
        };

        var settings = new OpenApiReaderSettings();
        var result = OpenApiDocument.Parse(wrapper.ToJsonString(), "json", settings);
        var errors = result.Diagnostic?.Errors ?? [];
        if (result.Document?.Components?.Schemas is not { } schemas
            || !schemas.TryGetValue(EventSchema.ComponentName, out var parsed)
            || errors.Count > 0)
        {
            throw new InvalidOperationException(
                $"{path} doesn't wrap into a valid OpenAPI 3.1 document: {string.Join("; ", errors.Select(e => e.Message))}");
        }

        return new EventSchema(parsed, path);
    }

    /// <summary>Every difference between <paramref name="value"/> and <paramref name="schema"/>; empty when it matches.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="value">The JSON value.</param>
    /// <returns>One message per difference, each naming its JSON path.</returns>
    public static IReadOnlyList<string> CheckSchema(IOpenApiSchema schema, JsonElement value)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var differences = new List<string>();
        Validate(schema, value, "$", differences);
        return differences;
    }

    #endregion

    #region Private methods

    /// <summary>Checks one value against its schema, recursing into <c>oneOf</c> branches, properties and items.</summary>
    private static void Validate(IOpenApiSchema schema, JsonElement value, string path, List<string> differences)
    {
        var shape = Shape.Collect(schema, path, differences);
        if (shape is null)
        {
            return;
        }

        if (shape.OneOf is { Count: > 0 })
        {
            ValidateOneOf(shape.OneOf, value, path, differences);
        }

        if (shape.Type is { } type && !Allows(type, value))
        {
            differences.Add($"{path}: expected {Describe(type)}, got {Describe(value)}");
            return;
        }

        if (shape.Enum is { Count: > 0 } allowed)
        {
            var actual = JsonNode.Parse(value.GetRawText());
            if (!allowed.Any(a => JsonNode.DeepEquals(a, actual)))
            {
                differences.Add($"{path}: {value.GetRawText()} is not one of [{string.Join(", ", allowed.Select(a => a?.ToJsonString() ?? "null"))}]");
            }
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                ValidateString(shape, value.GetString()!, path, differences);
                break;
            case JsonValueKind.Object:
                ValidateObject(shape, value, path, differences);
                break;
            case JsonValueKind.Array when shape.Items is not null:
                var index = 0;
                foreach (var item in value.EnumerateArray())
                {
                    Validate(shape.Items, item, $"{path}[{index++}]", differences);
                }

                break;
        }
    }

    /// <summary>
    /// Requires the value to match exactly one <c>oneOf</c> branch, and reports the closest
    /// branch's differences when it matches none.
    /// </summary>
    private static void ValidateOneOf(IList<IOpenApiSchema> branches, JsonElement value, string path, List<string> differences)
    {
        var results = branches.Select(branch =>
        {
            var branchDifferences = new List<string>();
            Validate(branch, value, path, branchDifferences);
            return branchDifferences;
        }).ToList();

        var matches = results.Count(r => r.Count == 0);
        if (matches == 1)
        {
            return;
        }

        var closest = results.OrderBy(r => r.Count).First();
        differences.Add(matches == 0
            ? $"{path}: matches none of the oneOf branches (closest: {string.Join("; ", closest)})"
            : $"{path}: matches {matches} oneOf branches, exactly one expected");
    }

    /// <summary>Checks a string against the schema's <c>format</c> and <c>pattern</c>.</summary>
    private static void ValidateString(Shape shape, string text, string path, List<string> differences)
    {
        var valid = shape.Format switch
        {
            "uuid" => Guid.TryParseExact(text, "D", out _),
            "date" => DatePattern().IsMatch(text)
                && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            "date-time" => DateTimePattern().IsMatch(text)
                && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _),
            "uri-reference" => Uri.TryCreate(text, UriKind.RelativeOrAbsolute, out _),
            _ => true,
        };
        if (!valid)
        {
            differences.Add($"{path}: \"{text}\" is not a valid {shape.Format}");
        }

        if (shape.Pattern is { } pattern && !Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
        {
            differences.Add($"{path}: \"{text}\" does not match {pattern}");
        }
    }

    /// <summary>
    /// Checks an object for missing required properties and for properties the contract doesn't
    /// declare, then checks each property's value against its schema.
    /// </summary>
    private static void ValidateObject(Shape shape, JsonElement value, string path, List<string> differences)
    {
        foreach (var required in shape.Required.Order(StringComparer.Ordinal))
        {
            if (!value.TryGetProperty(required, out _))
            {
                differences.Add($"{path}: missing required property '{required}'");
            }
        }

        foreach (var property in value.EnumerateObject())
        {
            var childPath = $"{path}.{property.Name}";
            if (shape.Properties.TryGetValue(property.Name, out var child))
            {
                Validate(child, property.Value, childPath, differences);
            }
            else if (shape.AdditionalProperties is not null)
            {
                Validate(shape.AdditionalProperties, property.Value, childPath, differences);
            }
            else if (shape.Properties.Count > 0 || !shape.AdditionalPropertiesAllowed)
            {
                differences.Add($"{path}: property '{property.Name}' is not declared in the contract");
            }
        }
    }

    /// <summary>Whether a JSON value's kind is one of the schema's types; a whole number also satisfies <c>integer</c>.</summary>
    private static bool Allows(JsonSchemaType type, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => type.HasFlag(JsonSchemaType.Null),
        JsonValueKind.True or JsonValueKind.False => type.HasFlag(JsonSchemaType.Boolean),
        JsonValueKind.String => type.HasFlag(JsonSchemaType.String),
        JsonValueKind.Object => type.HasFlag(JsonSchemaType.Object),
        JsonValueKind.Array => type.HasFlag(JsonSchemaType.Array),
        JsonValueKind.Number => type.HasFlag(JsonSchemaType.Number) || (type.HasFlag(JsonSchemaType.Integer) && IsInteger(value)),
        _ => false,
    };

    /// <summary>Whether a JSON number has no fractional part.</summary>
    private static bool IsInteger(JsonElement value) =>
        value.TryGetInt64(out _) || (value.TryGetDecimal(out var d) && d == decimal.Truncate(d));

    /// <summary>Names the schema's types for a difference message, for example <c>string or null</c>.</summary>
    private static string Describe(JsonSchemaType type) =>
        string.Join(" or ", Enum.GetValues<JsonSchemaType>().Where(t => type.HasFlag(t)).Select(t => t.ToString().ToLowerInvariant()));

    /// <summary>Names a JSON value's kind for a difference message, telling integers from other numbers.</summary>
    private static string Describe(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => IsInteger(value) ? "integer" : "number",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        _ => value.ValueKind.ToString().ToLowerInvariant(),
    };

    // RFC 3339 date-time: a full date, a time and an offset or Z.
    /// <summary>The shape of a <c>date-time</c> value, which <c>DateTimeOffset.TryParse</c> alone accepts too loosely.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})$", RegexOptions.CultureInvariant)]
    private static partial Regex DateTimePattern();

    /// <summary>The shape of a <c>date</c> value (RFC 3339 full-date), checked before parsing so <c>2026-1-5</c> fails.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();

    #endregion

    #region Nested types

    /// <summary>A schema with its <c>$ref</c> and <c>allOf</c> parts merged into one view.</summary>
    private sealed class Shape
    {
        /// <summary>The allowed JSON types, from the first merged part that declares any; <c>null</c> allows every type.</summary>
        public JsonSchemaType? Type { get; private set; }

        /// <summary>The declared properties of every merged part; the first declaration of a name wins.</summary>
        public Dictionary<string, IOpenApiSchema> Properties { get; } = new(StringComparer.Ordinal);

        /// <summary>The required property names of every merged part.</summary>
        public HashSet<string> Required { get; } = new(StringComparer.Ordinal);

        /// <summary>The schema that undeclared properties must match, if a part gives one.</summary>
        public IOpenApiSchema? AdditionalProperties { get; private set; }

        /// <summary>Whether undeclared properties are allowed; <c>false</c> as soon as one part forbids them.</summary>
        public bool AdditionalPropertiesAllowed { get; private set; } = true;

        /// <summary>The schema of an array's items, if a part gives one.</summary>
        public IOpenApiSchema? Items { get; private set; }

        /// <summary>The allowed values, if a part lists them.</summary>
        public IList<JsonNode>? Enum { get; private set; }

        /// <summary>The string format, such as <c>uuid</c> or <c>date-time</c>.</summary>
        public string? Format { get; private set; }

        /// <summary>The regular expression a string must match.</summary>
        public string? Pattern { get; private set; }

        /// <summary>The root schema's <c>oneOf</c> branches; <c>oneOf</c> inside <c>allOf</c> is unsupported.</summary>
        public IList<IOpenApiSchema>? OneOf { get; private set; }

        /// <summary>The merged view, or <c>null</c> after reporting an unsupported construct.</summary>
        public static Shape? Collect(IOpenApiSchema schema, string path, List<string> differences)
        {
            var shape = new Shape();
            return shape.Merge(schema, path, differences, isRoot: true) ? shape : null;
        }

        /// <summary>
        /// Folds one schema (after resolving its <c>$ref</c>) and its <c>allOf</c> parts into this
        /// view; <c>false</c> after reporting an unsupported construct.
        /// </summary>
        private bool Merge(IOpenApiSchema schema, string path, List<string> differences, bool isRoot)
        {
            if (schema is OpenApiSchemaReference reference)
            {
                if (reference.Target is null)
                {
                    differences.Add($"{path}: unresolved reference '{reference.Reference?.Id}'");
                    return false;
                }

                schema = reference.Target;
            }

            if (schema.AnyOf is { Count: > 0 } || schema.Not is not null || schema.Discriminator is not null
                || schema.PatternProperties is { Count: > 0 })
            {
                differences.Add($"{path}: unsupported schema construct (anyOf, not, discriminator or patternProperties)");
                return false;
            }

            if (schema.OneOf is { Count: > 0 } oneOf)
            {
                if (!isRoot || OneOf is not null)
                {
                    differences.Add($"{path}: unsupported schema construct (oneOf inside allOf)");
                    return false;
                }

                OneOf = oneOf;
            }

            Type ??= schema.Type;
            Items ??= schema.Items;
            Enum ??= schema.Enum;
            Format ??= schema.Format;
            Pattern ??= schema.Pattern;
            AdditionalProperties ??= schema.AdditionalProperties;
            AdditionalPropertiesAllowed &= schema.AdditionalPropertiesAllowed;
            foreach (var (name, property) in schema.Properties ?? new Dictionary<string, IOpenApiSchema>())
            {
                Properties.TryAdd(name, property);
            }

            Required.UnionWith(schema.Required ?? new HashSet<string>());

            foreach (var part in schema.AllOf ?? [])
            {
                if (!Merge(part, path, differences, isRoot: false))
                {
                    return false;
                }
            }

            return true;
        }
    }

    #endregion
}
