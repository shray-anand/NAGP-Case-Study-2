using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>Teams (US2, FR-016 to FR-018, data-model.md section 1).</summary>
public sealed class TeamTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    #region Constants and fields

    /// <summary>The administrator's team route, for creating and listing teams.</summary>
    private static readonly Uri AdminTeams = new("/api/identity/admin/teams", UriKind.Relative);

    #endregion

    #region Tests

    /// <summary>
    /// FR-016, US2: an administrator creates a team with a trimmed name and no members, and
    /// <c>team_created</c> names the administrator as the actor.
    /// </summary>
    [Fact]
    public async Task An_administrator_creates_a_team_with_no_members()
    {
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());
        var name = factory.NewTeamName("Platform Engineering");

        using var response = await admin.PostAsJsonAsync(AdminTeams, new { name = $"  {name} " }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var team = await IdentityFactory.AssertMatchesContract(response, "adminCreateTeam");
        Assert.Equal(name, team.GetProperty("name").GetString());
        Assert.Equal(0, team.GetProperty("memberCount").GetInt32());
        var created = Assert.Single(factory.Logs.WithEvent("team_created"), e => Equals(e["teamId"], team.GetProperty("id").GetGuid()));
        var adminUser = await factory.ReadUserByEmailAsync(IdentityFactory.AdminEmail);
        Assert.Equal(adminUser!.Id.ToString(), created["actorId"]);
    }

    /// <summary>FR-016: a team name that differs from an existing one only in case and surrounding spaces is a 409.</summary>
    [Fact]
    public async Task A_name_that_differs_only_in_case_and_spaces_is_a_conflict()
    {
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());
        var name = factory.NewTeamName("Platform Engineering");
        using var first = await admin.PostAsJsonAsync(AdminTeams, new { name }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var second = await admin.PostAsJsonAsync(
            AdminTeams, new { name = $" {name.ToLowerInvariant()} " }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await IdentityFactory.AssertMatchesContract(second, "adminCreateTeam");
        Assert.Equal("A team with this name already exists.", problem.GetProperty("detail").GetString());
    }

    /// <summary>FR-005: an empty, blank, missing or 61-character team name is a 400 with a field error on <c>name</c>.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("61")]
    public async Task A_name_outside_1_to_60_characters_is_a_field_error(string? name)
    {
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());
        if (name == "61")
        {
            name = new string('t', 61);
        }

        using var response = await admin.PostAsJsonAsync(AdminTeams, new { name }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await IdentityFactory.AssertMatchesContract(response, "adminCreateTeam");
        Assert.Equal(["Use 1 to 60 characters."], problem.GetProperty("errors").GetProperty("name").EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>FR-018: the administrator's team list is ordered by name and its member counts leave out deactivated accounts.</summary>
    [Fact]
    public async Task The_admin_list_is_ordered_by_name_and_counts_only_active_members()
    {
        var team = await factory.SeedTeamAsync();
        await factory.SeedUserAsync(teamId: team.Id);
        await factory.SeedUserAsync(teamId: team.Id);
        await factory.SeedUserAsync(teamId: team.Id, status: "deactivated");
        await factory.SeedTeamAsync();
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        using var response = await admin.GetAsync(new Uri("/api/identity/admin/teams?pageSize=100", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await IdentityFactory.AssertMatchesContract(response, "adminListTeams");
        var items = page.GetProperty("items").EnumerateArray().ToList();
        var names = items.Select(i => i.GetProperty("name").GetString()!).ToList();
        Assert.Equal(names.OrderBy(n => n.ToLowerInvariant(), StringComparer.Ordinal), names);
        Assert.Equal(2, Count(items, team.Name));
        Assert.Equal(1, Count(items, "Administration"));
        Assert.Equal(1, page.GetProperty("page").GetInt32());
        Assert.Equal(100, page.GetProperty("pageSize").GetInt32());
        Assert.Equal(items.Count, page.GetProperty("total").GetInt32());
    }

    /// <summary>FR-017: an anonymous caller pages through the team list, which holds only IDs and names.</summary>
    [Fact]
    public async Task Anyone_can_list_team_ids_and_names_a_page_at_a_time()
    {
        await factory.SeedTeamAsync();
        await factory.SeedTeamAsync();
        using var anonymous = factory.CreateClient();

        using var first = await anonymous.GetAsync(new Uri("/api/identity/teams?page=1&pageSize=1", UriKind.Relative), TestContext.Current.CancellationToken);
        using var second = await anonymous.GetAsync(new Uri("/api/identity/teams?page=2&pageSize=1", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var page1 = await IdentityFactory.AssertMatchesContract(first, "listTeams");
        var page2 = await IdentityFactory.AssertMatchesContract(second, "listTeams");
        Assert.True(page1.GetProperty("total").GetInt32() >= 3);
        var item = Assert.Single(page1.GetProperty("items").EnumerateArray());
        Assert.Equal(["id", "name"], item.EnumerateObject().Select(p => p.Name));
        Assert.NotEqual(item.GetProperty("id").GetGuid(), page2.GetProperty("items")[0].GetProperty("id").GetGuid());
    }

    /// <summary>An out-of-range or non-numeric page or page size is a 400 naming that field, on both team lists.</summary>
    [Theory]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("page=abc", "page")]
    [InlineData("page=0", "page")]
    public async Task A_malformed_page_is_a_validation_problem_naming_the_field(string query, string field)
    {
        using var anonymous = factory.CreateClient();
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        foreach (var (client, path, operationId) in new[]
                 {
                     (anonymous, "/api/identity/teams", "listTeams"),
                     (admin, "/api/identity/admin/teams", "adminListTeams"),
                 })
        {
            using var response = await client.GetAsync(new Uri($"{path}?{query}", UriKind.Relative), TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await IdentityFactory.AssertMatchesContract(response, operationId);
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"{path}?{query} has no '{field}' error");
        }
    }

    #endregion

    #region Private methods

    /// <summary>The member count of the team named <paramref name="name"/> in a list page.</summary>
    private static int Count(List<JsonElement> items, string name) =>
        items.Single(i => i.GetProperty("name").GetString() == name).GetProperty("memberCount").GetInt32();

    #endregion
}
