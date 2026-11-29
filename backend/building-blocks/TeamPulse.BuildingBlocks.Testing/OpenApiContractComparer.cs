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
    #region Public methods

    /// <summary>Loads <c>contracts/openapi/&lt;serviceName&gt;.yaml</c>.</summary>
    /// <param name="serviceName">The service name, which is also the contract's file name, for example <c>identity</c>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The parsed contract.</returns>
    /// <exception cref="InvalidOperationException">The file is not a valid OpenAPI document.</exception>
    public static async Task<OpenApiDocument> LoadContractAsync(string serviceName, CancellationToken cancellationToken)
    {
        var path = RepositoryPaths.Combine("contracts", "openapi", $"{serviceName}.yaml");
        await using var stream = File.OpenRead(path);
        return Require(await OpenApiDocument.LoadAsync(stream, "yaml", Settings(), cancellationToken), path);
    }

    /// <summary>Parses a served JSON document.</summary>
    /// <param name="json">The document the service served, as JSON.</param>
    /// <param name="source">Where the document came from, such as its URL, named in error messages.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="InvalidOperationException">The text is not a valid OpenAPI document.</exception>
    public static OpenApiDocument ParseServed(string json, string source) =>
        Require(OpenApiDocument.Parse(json, "json", Settings()), source);

    /// <summary>Every difference between the two documents; empty when they match.</summary>
    /// <param name="contract">The contract from <c>contracts/openapi/</c>.</param>
    /// <param name="served">The document the service serves.</param>
    /// <param name="pendingOperationIds">
    /// Contract operations the service doesn't serve yet (specs/003-habits-activity-logging tasks,
    /// "Contract test"). They are left out of the comparison, and a path whose operations are all
    /// pending is too. Serving a pending operation is itself a difference, so the list can't go stale.
    /// </param>
    /// <returns>One message per difference, naming what the contract has and the service lacks, or the reverse.</returns>
    /// <exception cref="ArgumentNullException">Either document is <c>null</c>.</exception>
    public static IReadOnlyList<string> Compare(
        OpenApiDocument contract, OpenApiDocument served, IReadOnlySet<string>? pendingOperationIds = null)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(served);
        var pending = pendingOperationIds ?? new HashSet<string>();
        var differences = new List<string>();

        CompareSets("security schemes", SchemeNames(contract), SchemeNames(served), differences);
        CompareSets("document security", SecurityNames(contract.Security), SecurityNames(served.Security), differences);

        var servedPaths = served.Paths ?? [];
        foreach (var operationId in ServedOperationIds(served).Where(pending.Contains).Order(StringComparer.Ordinal))
        {
            differences.Add($"pending operations: the service already serves '{operationId}'; remove it from PendingOperationIds");
        }

        var contractPaths = (contract.Paths ?? [])
            .Where(p => pending.Count == 0
                || (p.Value.Operations ?? []).Values.Any(o => o.OperationId is null || !pending.Contains(o.OperationId)))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        CompareSets("paths", contractPaths.Keys, servedPaths.Keys, differences);

        foreach (var (path, contractItem) in contractPaths)
        {
            if (!servedPaths.TryGetValue(path, out var servedItem))
            {
                continue;
            }

            var contractOps = (contractItem.Operations ?? [])
                .Where(o => o.Value.OperationId is null || !pending.Contains(o.Value.OperationId))
                .ToDictionary(o => o.Key, o => o.Value);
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

    #endregion

    #region Private methods

    /// <summary>Reader settings that accept YAML as well as JSON, since contracts are YAML.</summary>
    private static OpenApiReaderSettings Settings()
    {
        var settings = new OpenApiReaderSettings();
        settings.AddYamlReader();
        return settings;
    }

    /// <summary>The parsed document, or an exception listing every parse error, so a broken contract fails loudly.</summary>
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

    /// <summary>The <c>operationId</c> of every operation the document describes.</summary>
    private static IEnumerable<string> ServedOperationIds(OpenApiDocument document) =>
        (document.Paths ?? [])
            .SelectMany(p => p.Value.Operations ?? [])
            .Select(o => o.Value.OperationId)
            .OfType<string>();

    /// <summary>The names of the document's security schemes.</summary>
    private static IEnumerable<string> SchemeNames(OpenApiDocument document) =>
        document.Components?.SecuritySchemes?.Keys ?? Enumerable.Empty<string>();

    /// <summary>The scheme names that a list of security requirements refers to.</summary>
    private static IEnumerable<string> SecurityNames(IEnumerable<OpenApiSecurityRequirement>? requirements) =>
        (requirements ?? []).SelectMany(r => r.Keys).Select(k => k.Reference?.Id ?? "?");

    /// <summary>Adds a difference for each name only the contract has and each name only the service has, in ordinal order.</summary>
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

    #endregion
}
