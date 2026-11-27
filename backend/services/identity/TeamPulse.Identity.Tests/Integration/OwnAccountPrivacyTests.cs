using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// Employees and managers see their own account and nobody else's (US5, FR-027). Every endpoint
/// outside <c>/admin</c> is read from the running service, so a new one is covered automatically.
/// </summary>
public sealed partial class OwnAccountPrivacyTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    [Fact]
    public async Task No_endpoint_outside_admin_returns_another_persons_account_to_an_employee_or_manager()
    {
        var other = await factory.SeedUserAsync();
        var employee = await factory.SeedUserAsync();
        var manager = await factory.SeedUserAsync(role: "manager", teamId: other.TeamId);
        var endpoints = NonAdminOperations();
        Assert.Contains(endpoints, e => e.Path == "/api/identity/me");

        foreach (var caller in new[] { employee, manager })
        {
            using var client = factory.CreateClient(await factory.SignInAsync(caller.Email, caller.Password));
            foreach (var (method, path) in endpoints)
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
                if (method is "POST" or "PUT")
                {
                    request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                }

                using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
                var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

                Assert.DoesNotContain(other.Id.ToString(), body, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(other.Email, body, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(other.DisplayName, body, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public async Task An_employee_cannot_tell_whether_an_account_exists_from_an_admin_operation()
    {
        var other = await factory.SeedUserAsync();
        var employee = await factory.SeedUserAsync();
        using var client = factory.CreateClient(await factory.SignInAsync(employee.Email, employee.Password));

        var existing = await ForbiddenBodyAsync(client, other.Id);
        var missing = await ForbiddenBodyAsync(client, Guid.CreateVersion7());

        Assert.Equal(existing, missing);
    }

    [Fact]
    public async Task The_team_list_returns_only_ids_and_names_even_with_a_token()
    {
        var employee = await factory.SeedUserAsync();
        using var client = factory.CreateClient(await factory.SignInAsync(employee.Email, employee.Password));

        using var response = await client.GetAsync(new Uri("/api/identity/teams", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await IdentityFactory.AssertMatchesContract(response, "listTeams");
        Assert.All(page.GetProperty("items").EnumerateArray(), item => Assert.Equal(["id", "name"], item.EnumerateObject().Select(p => p.Name)));
    }

    [Fact]
    public async Task A_manager_sees_their_managed_team_in_their_own_account()
    {
        var managed = await factory.SeedTeamAsync();
        var manager = await factory.SeedUserAsync(role: "manager", managedTeamId: managed.Id);
        using var client = factory.CreateClient(await factory.SignInAsync(manager.Email, manager.Password));

        using var response = await client.GetAsync(new Uri("/api/identity/me", UriKind.Relative), TestContext.Current.CancellationToken);

        var account = await IdentityFactory.AssertMatchesContract(response, "getMe");
        Assert.Equal(manager.Id, account.GetProperty("id").GetGuid());
        Assert.Equal("manager", account.GetProperty("role").GetString());
        Assert.Equal(managed.Id, account.GetProperty("managedTeam").GetProperty("id").GetGuid());
        Assert.Equal(managed.Name, account.GetProperty("managedTeam").GetProperty("name").GetString());
    }

    private static async Task<string> ForbiddenBodyAsync(HttpClient client, Guid userId)
    {
        using var content = new StringContent("""{"role":"admin"}""", Encoding.UTF8, "application/json");
        using var response = await client.PutAsync(
            new Uri($"/api/identity/admin/users/{userId}/role", UriKind.Relative), content, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await IdentityFactory.AssertMatchesContract(response, "adminSetRole");
        // `instance` echoes the caller's own request path, so it differs by the ID they sent; it
        // says nothing about whether that account exists.
        return JsonSerializer.Serialize(body.EnumerateObject()
            .Where(p => p.Name is not ("correlationId" or "traceId" or "instance"))
            .ToDictionary(p => p.Name, p => p.Value.ToString()));
    }

    private List<(string Method, string Path)> NonAdminOperations() =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is { } raw
                && raw.StartsWith("/api/identity/", StringComparison.Ordinal)
                && !raw.StartsWith("/api/identity/admin", StringComparison.Ordinal))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(method => (
                method,
                RouteParameter().Replace(e.RoutePattern.RawText!.Replace("{documentName}", "v1", StringComparison.Ordinal), Guid.CreateVersion7().ToString()))))
            .ToList();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
