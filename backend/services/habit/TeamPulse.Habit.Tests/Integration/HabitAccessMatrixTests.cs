using System.Net;
using System.Text.Json;

namespace TeamPulse.Habits.Tests.Integration;

/// <summary>
/// The privacy matrix (FR-012, FR-034, SC-006): every actor, against every kind of habit, for every
/// operation, gets exactly the status of the access table in data-model.md section 1, and no list
/// contains a habit the actor can't read.
/// </summary>
public sealed class HabitAccessMatrixTests(HabitFactory factory) : IClassFixture<HabitFactory>
{
    #region Properties

    /// <summary>Every actor × habit kind.</summary>
    public static TheoryData<string, string> Cells
    {
        get
        {
            var cells = new TheoryData<string, string>();
            foreach (var actor in new[] { "owner", "teammate", "other-team", "manager-of-team", "admin-elsewhere" })
            {
                foreach (var habit in new[] { "private-active", "shared-active", "shared-completed", "shared-archived" })
                {
                    cells.Add(actor, habit);
                }
            }

            return cells;
        }
    }

    #endregion

    #region Tests

    /// <summary>Read, edit and status answer exactly the access table's status for the actor and the habit.</summary>
    /// <param name="actor">Who calls.</param>
    /// <param name="kind">Which habit.</param>
    [Theory]
    [MemberData(nameof(Cells))]
    public async Task Each_operation_answers_the_access_tables_status(string actor, string kind)
    {
        var owner = TestMembers.Create(factory);
        var caller = Actor(actor, owner);

        var readHabit = await HabitOfKindAsync(owner, kind);
        var editHabit = await HabitOfKindAsync(owner, kind);
        var statusHabit = await HabitOfKindAsync(owner, kind);

        using var read = await factory.SendAsync(caller, HttpMethod.Get, $"{HabitFactory.HabitsPath}/{readHabit.Id}");
        using var edit = await factory.SendAsync(caller, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{editHabit.Id}",
            new { name = editHabit.Name, visibility = editHabit.Visibility });
        using var status = await factory.SendAsync(caller, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{statusHabit.Id}/status", new { status = "archived" });

        var (expectedRead, expectedEdit, expectedStatus) = Expected(actor, kind);
        Assert.Equal(expectedRead, read.StatusCode);
        Assert.Equal(expectedEdit, edit.StatusCode);
        Assert.Equal(expectedStatus, status.StatusCode);
        await HabitFactory.AssertMatchesContract(read, "getHabit");
        await HabitFactory.AssertMatchesContract(edit, "updateHabit");
        await HabitFactory.AssertMatchesContract(status, "setHabitStatus");
    }

    /// <summary>Neither list ever contains a habit the actor can't read, and the team list never the actor's own.</summary>
    /// <param name="actor">Who calls.</param>
    /// <param name="kind">Which habit.</param>
    [Theory]
    [MemberData(nameof(Cells))]
    public async Task Lists_never_contain_an_unreadable_habit(string actor, string kind)
    {
        var owner = TestMembers.Create(factory);
        var caller = Actor(actor, owner);
        var habit = await HabitOfKindAsync(owner, kind);

        using var own = await factory.SendAsync(caller, HttpMethod.Get, $"{HabitFactory.HabitsPath}?status=active&status=completed&status=archived");
        using var team = await factory.SendAsync(caller, HttpMethod.Get, $"{HabitFactory.HabitsPath}/team");
        var inOwn = Ids(await HabitFactory.AssertMatchesContract(own, "listOwnHabits")).Contains(habit.Id);
        var inTeam = Ids(await HabitFactory.AssertMatchesContract(team, "listTeamHabits")).Contains(habit.Id);

        Assert.Equal(actor == "owner", inOwn);
        var readableByTeammate = actor == "teammate" && kind is "shared-active" or "shared-completed";
        Assert.Equal(readableByTeammate, inTeam);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The expected read, edit and status codes. A teammate reads only a shared active or completed
    /// habit and can't write it; the owner can do everything except edit an archived habit; everyone
    /// else, whatever their role, gets 404.
    /// </summary>
    private static (HttpStatusCode Read, HttpStatusCode Edit, HttpStatusCode Status) Expected(string actor, string kind)
    {
        if (actor == "owner")
        {
            return (HttpStatusCode.OK, kind == "shared-archived" ? HttpStatusCode.Conflict : HttpStatusCode.OK, HttpStatusCode.OK);
        }

        var readable = kind is "shared-active" or "shared-completed";
        return actor == "teammate" && readable
            ? (HttpStatusCode.OK, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)
            : (HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound);
    }

    /// <summary>
    /// The caller for <paramref name="actor"/>: the owner, a teammate, a member of another team, a
    /// manager whose managed team is the owner's team but who belongs elsewhere, or an administrator
    /// from another team.
    /// </summary>
    private TestMember Actor(string actor, TestMember owner) => actor switch
    {
        "owner" => owner,
        "teammate" => TestMembers.TeammateOf(factory, owner),
        "other-team" => TestMembers.Create(factory),
        "manager-of-team" => TestMembers.Create(factory, role: "manager", managedTeamId: owner.TeamId),
        _ => TestMembers.Create(factory, role: "admin"),
    };

    /// <summary>A fresh habit of <paramref name="kind"/> owned by <paramref name="owner"/>.</summary>
    private async Task<HabitDto> HabitOfKindAsync(TestMember owner, string kind)
    {
        var habit = await factory.CreateHabitAsync(owner, visibility: kind.StartsWith("shared", StringComparison.Ordinal) ? "team-shared" : "private");
        if (kind.EndsWith("completed", StringComparison.Ordinal))
        {
            habit = await factory.SetStatusAsync(owner, habit.Id, "completed");
        }
        else if (kind.EndsWith("archived", StringComparison.Ordinal))
        {
            habit = await factory.SetStatusAsync(owner, habit.Id, "archived");
        }

        return habit;
    }

    /// <summary>The IDs of a page's items.</summary>
    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();

    #endregion
}
