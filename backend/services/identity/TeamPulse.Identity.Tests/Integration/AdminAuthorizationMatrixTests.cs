using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// Every operation under <c>/api/identity/admin</c> refuses employees and managers with 403 and
/// anonymous callers with 401 (FR-038, SC-005, research R13). The endpoints are read from the
/// running service, so an admin endpoint added later is covered without changing this test.
/// </summary>
public sealed partial class AdminAuthorizationMatrixTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    private const string AdminPrefix = "/api/identity/admin";

    [Fact]
    public async Task Every_admin_operation_refuses_employees_managers_and_anonymous_callers()
    {
        var operations = AdminOperations();
        Assert.NotEmpty(operations);

        var employee = await factory.SeedUserAsync(role: "employee");
        var manager = await factory.SeedUserAsync(role: "manager");
        using var asEmployee = factory.CreateClient(await factory.SignInAsync(employee.Email, employee.Password));
        using var asManager = factory.CreateClient(await factory.SignInAsync(manager.Email, manager.Password));
        using var anonymous = factory.CreateClient();

        foreach (var (method, path, operationId) in operations)
        {
            foreach (var (client, expected, who) in new[]
                     {
                         (asEmployee, HttpStatusCode.Forbidden, "employee"),
                         (asManager, HttpStatusCode.Forbidden, "manager"),
                         (anonymous, HttpStatusCode.Unauthorized, "anonymous"),
                     })
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
                if (method is "POST" or "PUT")
                {
                    request.Content = new StringContent("""{"name":"x","role":"admin","status":"active"}""", Encoding.UTF8, "application/json");
                }

                using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

                Assert.True(expected == response.StatusCode, $"{method} {path} as {who}: expected {(int)expected}, got {(int)response.StatusCode}");
                await IdentityFactory.AssertMatchesContract(response, operationId);
            }
        }
    }

    [Fact]
    public void The_matrix_covers_every_admin_operation_in_the_contract()
    {
        var served = AdminOperations().Select(o => o.OperationId).Order(StringComparer.Ordinal);

        Assert.Equal(["adminCreateTeam", "adminListTeams", "adminListUsers", "adminSetRole", "adminSetStatus"], served);
    }

    /// <summary>Every admin endpoint, with a placeholder UUID in place of each route parameter.</summary>
    private List<(string Method, string Path, string OperationId)> AdminOperations() =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith(AdminPrefix, StringComparison.Ordinal) == true)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(method => (
                method,
                RouteParameter().Replace(e.RoutePattern.RawText!, Guid.CreateVersion7().ToString()),
                e.Metadata.GetMetadata<EndpointNameMetadata>()?.EndpointName ?? $"{method} {e.RoutePattern.RawText}")))
            .ToList();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
