using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.OpenApi;

/// <summary>
/// Anonymous operations say they need no token (specs/002-identity research R9). The assertions
/// read the raw served JSON: the contract comparer parses both documents with the same reader, so
/// a reader that turned <c>[]</c> into null would make that comparison pass without proving
/// anything.
/// </summary>
public sealed class AnonymousSecurityTests
{
    #region Constants and fields

    /// <summary>The documented path of the endpoint marked anonymous.</summary>
    private const string OpenPath = TeamPulseTestHost.Prefix + "/open";

    /// <summary>The documented path of the endpoint left secure by default.</summary>
    private const string ClosedPath = TeamPulseTestHost.Prefix + "/closed";

    #endregion

    #region Tests

    /// <summary>An anonymous operation overrides the document's bearer requirement with an explicit empty <c>security</c> list (R9).</summary>
    [Fact]
    public async Task An_anonymous_operation_declares_an_empty_security_list()
    {
        using var document = await ServedDocumentAsync();

        var operation = Operation(document, OpenPath);

        Assert.True(operation.TryGetProperty("security", out var security), "the anonymous operation has no security property");
        Assert.Equal(JsonValueKind.Array, security.ValueKind);
        Assert.Equal(0, security.GetArrayLength());
    }

    /// <summary>A protected operation declares no <c>security</c> of its own and relies on the single document-level bearer requirement (R9).</summary>
    [Fact]
    public async Task A_protected_operation_inherits_the_document_level_bearer_requirement()
    {
        using var document = await ServedDocumentAsync();

        var operation = Operation(document, ClosedPath);

        Assert.False(operation.TryGetProperty("security", out _), "the protected operation overrides the document security");
        var requirement = Assert.Single(document.RootElement.GetProperty("security").EnumerateArray());
        Assert.True(requirement.TryGetProperty("bearerAuth", out _));
    }

    #endregion

    #region Private methods

    /// <summary>Starts a host with one anonymous and one protected endpoint and returns its served OpenAPI document as raw JSON.</summary>
    private static async Task<JsonDocument> ServedDocumentAsync()
    {
        await using var host = await TeamPulseTestHost.StartAsync(api =>
        {
            api.MapGet("/open", () => Results.Ok()).AllowAnonymous();
            api.MapGet("/closed", () => Results.Ok());
        });

        using var response = await host.GetAsync($"{TeamPulseTestHost.Prefix}/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>The GET operation documented for <paramref name="path"/>.</summary>
    private static JsonElement Operation(JsonDocument document, string path) =>
        document.RootElement.GetProperty("paths").GetProperty(path).GetProperty("get");

    #endregion
}
