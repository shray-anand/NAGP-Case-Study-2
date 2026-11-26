using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// Compares a service's served OpenAPI document with its contract in
/// <c>contracts/openapi/&lt;service&gt;.yaml</c> (research R6). The comparison is semantic: path
/// set, operations per path, response status codes and security requirements.
/// </summary>
public static class OpenApiContractComparer
{
    /// <summary>Loads <c>contracts/openapi/&lt;serviceName&gt;.yaml</c>.</summary>
    public static async Task<OpenApiDocument> LoadContractAsync(string serviceName, CancellationToken cancellationToken)
    {
        var path = RepositoryPaths.Combine("contracts", "openapi", $"{serviceName}.yaml");
        await using var stream = File.OpenRead(path);
        return Require(await OpenApiDocument.LoadAsync(stream, "yaml", Settings(), cancellationToken), path);
    }

    /// <summary>Parses a served JSON document.</summary>
    public static OpenApiDocument ParseServed(string json, string source) =>
        Require(OpenApiDocument.Parse(json, "json", Settings()), source);

    /// <summary>Every difference between the two documents; empty when they match.</summary>
    public static IReadOnlyList<string> Compare(OpenApiDocument contract, OpenApiDocument served)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(served);
        var differences = new List<string>();

        CompareSets("security schemes", SchemeNames(contract), SchemeNames(served), differences);
        CompareSets("document security", SecurityNames(contract.Security), SecurityNames(served.Security), differences);

        var contractPaths = contract.Paths ?? [];
        var servedPaths = served.Paths ?? [];
        CompareSets("paths", contractPaths.Keys, servedPaths.Keys, differences);

        foreach (var (path, contractItem) in contractPaths)
        {
            if (!servedPaths.TryGetValue(path, out var servedItem))
            {
                continue;
            }

            var contractOps = contractItem.Operations ?? [];
            var servedOps = servedItem.Operations ?? [];
            CompareSets($"operations of {path}", contractOps.Keys.Select(m => m.Method), servedOps.Keys.Select(m => m.Method), differences);

            foreach (var (method, contractOp) in contractOps)
            {
                if (!servedOps.TryGetValue(method, out var servedOp))
                {
                    continue;
                }

                var where = $"{method.Method} {path}";
                CompareSets($"responses of {where}", (contractOp.Responses ?? []).Keys, (servedOp.Responses ?? []).Keys, differences);
                CompareSets(
                    $"security of {where}",
                    SecurityNames(contractOp.Security ?? contract.Security),
                    SecurityNames(servedOp.Security ?? served.Security),
                    differences);
            }
        }

        return differences;
    }

    private static OpenApiReaderSettings Settings()
    {
        var settings = new OpenApiReaderSettings();
        settings.AddYamlReader();
        return settings;
    }

    private static OpenApiDocument Require(ReadResult result, string source)
    {
        var errors = result.Diagnostic?.Errors ?? [];
        if (result.Document is null || errors.Count > 0)
        {
            throw new InvalidOperationException(
                $"{source} is not a valid OpenAPI document: {string.Join("; ", errors.Select(e => e.Message))}");
        }

        return result.Document;
    }

    private static IEnumerable<string> SchemeNames(OpenApiDocument document) =>
        document.Components?.SecuritySchemes?.Keys ?? Enumerable.Empty<string>();

    private static IEnumerable<string> SecurityNames(IEnumerable<OpenApiSecurityRequirement>? requirements) =>
        (requirements ?? []).SelectMany(r => r.Keys).Select(k => k.Reference?.Id ?? "?");

    private static void CompareSets(string what, IEnumerable<string> expected, IEnumerable<string> actual, List<string> differences)
    {
        var expectedSet = expected.ToHashSet(StringComparer.Ordinal);
        var actualSet = actual.ToHashSet(StringComparer.Ordinal);
        foreach (var missing in expectedSet.Except(actualSet).Order(StringComparer.Ordinal))
        {
            differences.Add($"{what}: contract has '{missing}', the service does not");
        }

        foreach (var extra in actualSet.Except(expectedSet).Order(StringComparer.Ordinal))
        {
            differences.Add($"{what}: the service has '{extra}', the contract does not");
        }
    }
}
