using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>The user list, role and status changes (US4, FR-019 to FR-024).</summary>
public sealed class UserAdminTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    #region Tests

    /// <summary>
    /// FR-019, US4: the user list filters by team, role and status, pages, orders by display name and
    /// shows each account's team and managed team.
    /// </summary>
    [Fact]
    public async Task The_list_filters_by_team_role_and_status_pages_and_orders_by_display_name()
    {
        var team = await factory.SeedTeamAsync();
        var managed = await factory.SeedTeamAsync();
        var charlie = await factory.SeedUserAsync(displayName: factory.NewDisplayName("Charlie"), teamId: team.Id, status: "deactivated");
        var alpha = await factory.SeedUserAsync(displayName: factory.NewDisplayName("Alpha"), teamId: team.Id);
        var bravo = await factory.SeedUserAsync(displayName: factory.NewDisplayName("Bravo"), teamId: team.Id, role: "manager", managedTeamId: managed.Id);
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        var all = await ListAsync(admin, $"teamId={team.Id}");
        Assert.Equal([alpha.Id, bravo.Id, charlie.Id], Ids(all));
        Assert.Equal(3, all.GetProperty("total").GetInt32());

        var managers = await ListAsync(admin, $"teamId={team.Id}&role=manager");
        var manager = Assert.Single(managers.GetProperty("items").EnumerateArray());
        Assert.Equal(managed.Name, manager.GetProperty("managedTeam").GetProperty("name").GetString());
        Assert.Equal(team.Name, manager.GetProperty("team").GetProperty("name").GetString());
        Assert.Equal(bravo.Email, manager.GetProperty("email").GetString());

        Assert.Equal([charlie.Id], Ids(await ListAsync(admin, $"teamId={team.Id}&status=deactivated")));

        var page2 = await ListAsync(admin, $"teamId={team.Id}&pageSize=2&page=2");
        Assert.Equal([charlie.Id], Ids(page2));
        Assert.Equal(3, page2.GetProperty("total").GetInt32());
        Assert.Equal(2, page2.GetProperty("page").GetInt32());
    }

    /// <summary>FR-019: a well-formed team ID that matches no team gives an empty page, not an error.</summary>
    [Fact]
    public async Task An_unknown_but_well_formed_team_filter_gives_an_empty_page()
    {
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        var page = await ListAsync(admin, $"teamId={Guid.CreateVersion7()}");

        Assert.Empty(page.GetProperty("items").EnumerateArray());
        Assert.Equal(0, page.GetProperty("total").GetInt32());
    }

    /// <summary>FR-019: a malformed team, role, status, page or page size filter is a 400 naming that field.</summary>
    [Theory]
    [InlineData("teamId=x", "teamId")]
    [InlineData("role=boss", "role")]
    [InlineData("status=paused", "status")]
    [InlineData("page=abc", "page")]
    [InlineData("pageSize=500", "pageSize")]
    public async Task A_malformed_filter_is_a_validation_problem_naming_the_field(string query, string field)
    {
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        using var response = await admin.GetAsync(new Uri($"/api/identity/admin/users?{query}", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await IdentityFactory.AssertMatchesContract(response, "adminListUsers");
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _));
    }

    /// <summary>
    /// FR-020: making someone a manager without a managed team, or with a malformed or unknown one, is
    /// a 400 on <c>managedTeamId</c> and leaves the role unchanged.
    /// </summary>
    [Fact]
    public async Task Making_someone_a_manager_needs_an_existing_managed_team()
    {
        var user = await factory.SeedUserAsync();
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        foreach (var body in new object[]
                 {
                     new { role = "manager" },
                     new { role = "manager", managedTeamId = (string?)null },
                     new { role = "manager", managedTeamId = "x" },
                     new { role = "manager", managedTeamId = Guid.CreateVersion7().ToString() },
                 })
        {
            using var response = await PutAsync(admin, user.Id, "role", body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await IdentityFactory.AssertMatchesContract(response, "adminSetRole");
            Assert.Equal(
                ["Choose the team this manager views."],
                problem.GetProperty("errors").GetProperty("managedTeamId").EnumerateArray().Select(e => e.GetString()));
        }

        Assert.Equal("employee", (await factory.ReadUserAsync(user.Id))!.Role);
    }

    /// <summary>
    /// FR-020, FR-024: a promotion to manager shows in the next session's claims, an earlier session
    /// keeps its old claims and stays valid, and <c>role_changed</c> names the acting administrator.
    /// </summary>
    [Fact]
    public async Task A_new_manager_gets_the_managed_team_at_the_next_sign_in_and_old_sessions_keep_their_claims()
    {
        var user = await factory.SeedUserAsync();
        var managed = await factory.SeedTeamAsync();
        var before = await factory.SignInAsync(user.Email, user.Password);
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        using var response = await PutAsync(admin, user.Id, "role", new { role = "manager", managedTeamId = managed.Id.ToString() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changed = await IdentityFactory.AssertMatchesContract(response, "adminSetRole");
        Assert.Equal("manager", changed.GetProperty("role").GetString());
        Assert.Equal(managed.Id, changed.GetProperty("managedTeam").GetProperty("id").GetGuid());

        var after = new JsonWebToken(await factory.SignInAsync(user.Email, user.Password));
        Assert.Equal("manager", after.GetClaim("role").Value);
        Assert.Equal(managed.Id.ToString(), after.GetClaim("managed_team_id").Value);

        // FR-024: the earlier session is unchanged and still accepted until it expires.
        Assert.Equal("employee", new JsonWebToken(before).GetClaim("role").Value);
        using var old = factory.CreateClient(before);
        using var me = await old.GetAsync(new Uri("/api/identity/me", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        var logged = Assert.Single(factory.Logs.WithEvent("role_changed"), e => Equals(e["userId"], user.Id));
        Assert.Equal("manager", logged["role"]);
        Assert.Equal((await factory.ReadUserByEmailAsync(IdentityFactory.AdminEmail))!.Id.ToString(), logged["actorId"]);
    }

    /// <summary>FR-020: moving a manager to any other role clears the managed team, even when one is sent.</summary>
    [Theory]
    [InlineData("employee")]
    [InlineData("admin")]
    public async Task Leaving_the_manager_role_clears_the_managed_team(string role)
    {
        var user = await factory.SeedUserAsync(role: "manager");
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        using var response = await PutAsync(admin, user.Id, "role", new { role, managedTeamId = user.TeamId.ToString() });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changed = await IdentityFactory.AssertMatchesContract(response, "adminSetRole");
        Assert.Equal(JsonValueKind.Null, changed.GetProperty("managedTeam").ValueKind);
        var stored = (await factory.ReadUserAsync(user.Id))!;
        Assert.Equal(role, stored.Role);
        Assert.Null(stored.ManagedTeamId);
    }

    /// <summary>FR-022: a deactivated account can't sign in, signs in again once reactivated, and each change logs <c>status_changed</c>.</summary>
    [Fact]
    public async Task A_deactivated_account_cannot_sign_in_until_it_is_reactivated()
    {
        var user = await factory.SeedUserAsync();
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        using (var response = await PutAsync(admin, user.Id, "status", new { status = "deactivated" }))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var changed = await IdentityFactory.AssertMatchesContract(response, "adminSetStatus");
            Assert.Equal("deactivated", changed.GetProperty("status").GetString());
        }

        using (var refused = await factory.PostSignInAsync(user.Email, user.Password))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }

        using (var response = await PutAsync(admin, user.Id, "status", new { status = "active" }))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        await factory.SignInAsync(user.Email, user.Password);
        var logged = factory.Logs.WithEvent("status_changed").Where(e => Equals(e["userId"], user.Id)).Select(e => e["status"]);
        Assert.Equal(["deactivated", "active"], logged);
    }

    /// <summary>Setting the current role or status again is a 200 that logs no change and keeps the change time.</summary>
    [Fact]
    public async Task Setting_the_same_role_or_status_again_changes_nothing_and_logs_nothing()
    {
        var user = await factory.SeedUserAsync();
        var updatedAt = (await factory.ReadUserAsync(user.Id))!.UpdatedAt;
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        using var role = await PutAsync(admin, user.Id, "role", new { role = "employee" });
        using var status = await PutAsync(admin, user.Id, "status", new { status = "active" });

        Assert.Equal(HttpStatusCode.OK, role.StatusCode);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        await IdentityFactory.AssertMatchesContract(role, "adminSetRole");
        await IdentityFactory.AssertMatchesContract(status, "adminSetStatus");
        Assert.DoesNotContain(factory.Logs.WithEvent("role_changed"), e => Equals(e["userId"], user.Id));
        Assert.DoesNotContain(factory.Logs.WithEvent("status_changed"), e => Equals(e["userId"], user.Id));
        Assert.Equal(updatedAt, (await factory.ReadUserAsync(user.Id))!.UpdatedAt);
    }

    /// <summary>A role or status change for an unknown or malformed user ID is a 404 that matches the contract.</summary>
    [Theory]
    [InlineData("role", """{"role":"employee"}""")]
    [InlineData("status", """{"status":"active"}""")]
    public async Task An_unknown_or_malformed_user_id_is_404(string operation, string body)
    {
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        foreach (var id in new[] { Guid.CreateVersion7().ToString(), "x" })
        {
            using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
            using var response = await admin.PutAsync(
                new Uri($"/api/identity/admin/users/{id}/{operation}", UriKind.Relative), content, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            await IdentityFactory.AssertMatchesContract(response, operation == "role" ? "adminSetRole" : "adminSetStatus");
        }
    }

    /// <summary>FR-020, FR-022: an unknown role or status value is a 400 with a field error on that field.</summary>
    [Fact]
    public async Task An_invalid_role_or_status_is_a_field_error()
    {
        var user = await factory.SeedUserAsync();
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        using var role = await PutAsync(admin, user.Id, "role", new { role = "boss" });
        using var status = await PutAsync(admin, user.Id, "status", new { status = "paused" });

        Assert.Equal(HttpStatusCode.BadRequest, role.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, status.StatusCode);
        Assert.True((await IdentityFactory.AssertMatchesContract(role, "adminSetRole")).GetProperty("errors").TryGetProperty("role", out _));
        Assert.True((await IdentityFactory.AssertMatchesContract(status, "adminSetStatus")).GetProperty("errors").TryGetProperty("status", out _));
    }

    #endregion

    #region Private methods

    /// <summary>Lists users with <paramref name="query"/>, asserts a 200 that matches the contract, and returns the page.</summary>
    private static async Task<JsonElement> ListAsync(HttpClient admin, string query)
    {
        using var response = await admin.GetAsync(new Uri($"/api/identity/admin/users?{query}", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await IdentityFactory.AssertMatchesContract(response, "adminListUsers");
    }

    /// <summary>The account IDs on a list page, in order.</summary>
    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();

    /// <summary>Puts <paramref name="body"/> to the admin route for <paramref name="operation"/> (<c>role</c> or <c>status</c>) on <paramref name="userId"/>.</summary>
    private static Task<HttpResponseMessage> PutAsync(HttpClient admin, Guid userId, string operation, object body) =>
        admin.PutAsJsonAsync(new Uri($"/api/identity/admin/users/{userId}/{operation}", UriKind.Relative), body, TestContext.Current.CancellationToken);

    #endregion
}
