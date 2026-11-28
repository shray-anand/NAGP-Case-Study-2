using System.Text.Json;

namespace TeamPulse.Habits.Tests.Integration;

/// <summary>The team's shared habits (US5): what is listed, what never is, and how changes show.</summary>
public sealed class TeamHabitsTests(HabitFactory factory) : IClassFixture<HabitFactory>
{
    #region Constants and fields

    /// <summary>The team list.</summary>
    private const string Path = $"{HabitFactory.HabitsPath}/team";

    #endregion

    #region Tests

    /// <summary>US5-1: teammates' shared active and completed habits are listed newest first, with no owner field.</summary>
    [Fact]
    public async Task Lists_teammates_shared_active_and_completed_habits_newest_first()
    {
        var ana = TestMembers.Create(factory);
        var ben = TestMembers.TeammateOf(factory, ana);
        var cy = TestMembers.TeammateOf(factory, ana);
        var walk = await factory.CreateHabitAsync(ana, "exercise", "team-shared");
        var water = await factory.CreateHabitAsync(cy, "hydration", "team-shared", description: factory.NewDescription());
        await factory.SetStatusAsync(cy, water.Id, "completed");

        using var response = await factory.SendAsync(ben, HttpMethod.Get, Path);
        var body = await HabitFactory.AssertMatchesContract(response, "listTeamHabits");

        Assert.Equal([water.Id, walk.Id], Ids(body));
        var first = body.GetProperty("items")[0];
        Assert.Equal(["activityType", "description", "id", "name", "status"], first.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("completed", first.GetProperty("status").GetString());
    }

    /// <summary>US5-2: the caller's own, private, archived and other teams' habits are never listed.</summary>
    [Fact]
    public async Task Never_lists_own_private_archived_or_other_teams_habits()
    {
        var ana = TestMembers.Create(factory);
        var ben = TestMembers.TeammateOf(factory, ana);
        var outsider = TestMembers.Create(factory);
        await factory.CreateHabitAsync(ben, visibility: "team-shared");
        await factory.CreateHabitAsync(ana, visibility: "private");
        var archived = await factory.CreateHabitAsync(ana, visibility: "team-shared");
        await factory.SetStatusAsync(ana, archived.Id, "archived");
        await factory.CreateHabitAsync(outsider, visibility: "team-shared");

        using var response = await factory.SendAsync(ben, HttpMethod.Get, Path);

        Assert.Empty(Ids(await HabitFactory.AssertMatchesContract(response, "listTeamHabits")));
    }

    /// <summary>US5: <c>q</c> and <c>activityType</c> filter the team list, and it pages.</summary>
    [Fact]
    public async Task Filters_and_pages()
    {
        var ana = TestMembers.Create(factory);
        var ben = TestMembers.TeammateOf(factory, ana);
        var run = await factory.CreateHabitAsync(ana, "exercise", "team-shared", factory.NewName("Morning RUN"));
        var sleep = await factory.CreateHabitAsync(ana, "sleep", "team-shared");
        var water = await factory.CreateHabitAsync(ana, "hydration", "team-shared");

        using var byText = await factory.SendAsync(ben, HttpMethod.Get, $"{Path}?q=run");
        using var byType = await factory.SendAsync(ben, HttpMethod.Get, $"{Path}?activityType=sleep");
        using var paged = await factory.SendAsync(ben, HttpMethod.Get, $"{Path}?page=2&pageSize=2");

        Assert.Equal([run.Id], Ids(await HabitFactory.AssertMatchesContract(byText, "listTeamHabits")));
        Assert.Equal([sleep.Id], Ids(await HabitFactory.AssertMatchesContract(byType, "listTeamHabits")));
        var page = await HabitFactory.AssertMatchesContract(paged, "listTeamHabits");
        Assert.Equal([run.Id], Ids(page));
        Assert.Equal(3, page.GetProperty("total").GetInt32());
        Assert.NotEqual(Guid.Empty, water.Id);
    }

    /// <summary>US5-3: a habit disappears once its owner makes it private or archives it.</summary>
    [Fact]
    public async Task Disappears_when_made_private_or_archived()
    {
        var ana = TestMembers.Create(factory);
        var ben = TestMembers.TeammateOf(factory, ana);
        var walk = await factory.CreateHabitAsync(ana, visibility: "team-shared");
        var swim = await factory.CreateHabitAsync(ana, visibility: "team-shared");

        using var hide = await factory.SendAsync(ana, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{walk.Id}", new { name = walk.Name, visibility = "private" });
        await factory.SetStatusAsync(ana, swim.Id, "archived");
        using var response = await factory.SendAsync(ben, HttpMethod.Get, Path);

        Assert.Equal(System.Net.HttpStatusCode.OK, hide.StatusCode);
        Assert.Empty(Ids(await HabitFactory.AssertMatchesContract(response, "listTeamHabits")));
    }

    #endregion

    #region Private methods

    /// <summary>The IDs of a page's items, in order.</summary>
    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();

    #endregion
}
