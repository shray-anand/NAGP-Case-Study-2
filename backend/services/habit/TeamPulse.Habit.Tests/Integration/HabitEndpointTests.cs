using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TeamPulse.Habits.Application.Abstractions;
using TeamPulse.Habits.Application.Habits.Commands;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Tests.Integration;

/// <summary>The US1 acceptance scenarios against a real database (spec US1-1 to US1-5, FR-001 to FR-013).</summary>
public sealed class HabitEndpointTests(HabitFactory factory) : IClassFixture<HabitFactory>
{
    #region Constants and fields

    /// <summary>The habits API.</summary>
    private const string Path = HabitFactory.HabitsPath;

    #endregion

    #region Tests

    /// <summary>US1-1: creating answers 201 with a Location, defaults to private and starts active.</summary>
    [Fact]
    public async Task Create_answers_201_with_location_and_defaults_to_private()
    {
        var owner = TestMembers.Create(factory);
        var name = factory.NewName();
        var description = factory.NewDescription();

        using var response = await factory.SendAsync(owner, HttpMethod.Post, Path, new { name = $"  {name} ", description, activityType = "hydration" });
        var body = await HabitFactory.AssertMatchesContract(response, "createHabit");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = body.GetProperty("id").GetGuid();
        Assert.Equal($"/api/habits/{id}", response.Headers.Location?.OriginalString);
        Assert.Equal(name, body.GetProperty("name").GetString());
        Assert.Equal(description, body.GetProperty("description").GetString());
        Assert.Equal("private", body.GetProperty("visibility").GetString());
        Assert.Equal("active", body.GetProperty("status").GetString());
        Assert.True(body.GetProperty("ownedByCaller").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("completedOn").ValueKind);
    }

    /// <summary>US1-2: every invalid field gets its own message, keyed by its camelCase name.</summary>
    [Fact]
    public async Task Create_reports_a_field_error_for_each_invalid_field()
    {
        var owner = TestMembers.Create(factory);

        using var response = await factory.SendAsync(owner, HttpMethod.Post, Path,
            new { name = " ", description = new string('d', 501), activityType = "yoga", visibility = "public" });
        var body = await HabitFactory.AssertMatchesContract(response, "createHabit");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = body.GetProperty("errors");
        Assert.Equal(["activityType", "description", "name", "visibility"], errors.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Enter a name of up to 80 characters.", errors.GetProperty("name")[0].GetString());
    }

    /// <summary>An 81-character name is refused; 80 is accepted.</summary>
    [Fact]
    public async Task Create_enforces_the_80_character_name_limit()
    {
        var owner = TestMembers.Create(factory);

        using var tooLong = await factory.SendAsync(owner, HttpMethod.Post, Path, new { name = new string('n', 81), activityType = "sleep" });
        using var longest = await factory.SendAsync(owner, HttpMethod.Post, Path, new { name = factory.Scan.Register(new string('m', 80)), activityType = "sleep" });

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.Created, longest.StatusCode);
    }

    /// <summary>FR-007: the own list is newest first and holds active and completed habits by default.</summary>
    [Fact]
    public async Task Own_list_is_newest_first_and_defaults_to_active_and_completed()
    {
        var owner = TestMembers.Create(factory);
        var first = await factory.CreateHabitAsync(owner);
        var second = await factory.CreateHabitAsync(owner);
        var third = await factory.CreateHabitAsync(owner);
        await factory.SetStatusAsync(owner, second.Id, "completed");
        await factory.SetStatusAsync(owner, first.Id, "archived");

        using var response = await factory.SendAsync(owner, HttpMethod.Get, Path);
        var body = await HabitFactory.AssertMatchesContract(response, "listOwnHabits");

        Assert.Equal([third.Id, second.Id], Ids(body));
        Assert.Equal(2, body.GetProperty("total").GetInt32());
        Assert.All(body.GetProperty("items").EnumerateArray(), item => Assert.True(item.GetProperty("ownedByCaller").GetBoolean()));
    }

    /// <summary>US1-5: <c>status</c> repeats, and <c>activityType</c> filters by type.</summary>
    [Fact]
    public async Task Own_list_filters_by_repeatable_status_and_activity_type()
    {
        var owner = TestMembers.Create(factory);
        var sleep = await factory.CreateHabitAsync(owner, "sleep");
        var water = await factory.CreateHabitAsync(owner, "hydration");
        var archived = await factory.CreateHabitAsync(owner, "sleep");
        await factory.SetStatusAsync(owner, archived.Id, "archived");

        using var all = await factory.SendAsync(owner, HttpMethod.Get, $"{Path}?status=active&status=archived");
        using var sleepOnly = await factory.SendAsync(owner, HttpMethod.Get, $"{Path}?activityType=sleep");
        using var archivedSleep = await factory.SendAsync(owner, HttpMethod.Get, $"{Path}?activityType=sleep&status=archived");

        Assert.Equal([archived.Id, water.Id, sleep.Id], Ids(await HabitFactory.AssertMatchesContract(all, "listOwnHabits")));
        Assert.Equal([sleep.Id], Ids(await HabitFactory.AssertMatchesContract(sleepOnly, "listOwnHabits")));
        Assert.Equal([archived.Id], Ids(await HabitFactory.AssertMatchesContract(archivedSleep, "listOwnHabits")));
    }

    /// <summary>US1-5: <c>q</c> matches names case-insensitively, and <c>%</c> and <c>_</c> match literally.</summary>
    [Fact]
    public async Task Search_is_case_insensitive_and_literal()
    {
        var owner = TestMembers.Create(factory);
        var walk = await factory.CreateHabitAsync(owner, name: factory.NewName("Lunchtime WALK"));
        var percent = await factory.CreateHabitAsync(owner, name: factory.NewName("Give 100% effort"));
        var underscore = await factory.CreateHabitAsync(owner, name: factory.NewName("snake_case stretch"));
        await factory.CreateHabitAsync(owner, name: factory.NewName("Give 1000 effort"));

        Assert.Equal([walk.Id], await SearchAsync(owner, "walk"));
        Assert.Equal([percent.Id], await SearchAsync(owner, "%"));
        Assert.Equal([underscore.Id], await SearchAsync(owner, "e_c"));
    }

    /// <summary>Paging: <c>page</c> and <c>pageSize</c> pick the slice, and <c>total</c> counts every match.</summary>
    [Fact]
    public async Task Own_list_pages()
    {
        var owner = TestMembers.Create(factory);
        var created = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            created.Add((await factory.CreateHabitAsync(owner)).Id);
        }

        using var response = await factory.SendAsync(owner, HttpMethod.Get, $"{Path}?page=2&pageSize=2");
        var body = await HabitFactory.AssertMatchesContract(response, "listOwnHabits");

        Assert.Equal([created[2], created[1]], Ids(body));
        Assert.Equal(5, body.GetProperty("total").GetInt32());
        Assert.Equal(2, body.GetProperty("page").GetInt32());
    }

    /// <summary>Malformed query values give field errors, not a server error.</summary>
    [Fact]
    public async Task Malformed_list_queries_give_field_errors()
    {
        var owner = TestMembers.Create(factory);

        using var response = await factory.SendAsync(owner, HttpMethod.Get, $"{Path}?status=deleted&activityType=yoga&page=0&q={new string('q', 81)}");
        var body = await HabitFactory.AssertMatchesContract(response, "listOwnHabits");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["activityType", "page", "q", "status"], body.GetProperty("errors").EnumerateObject().Select(p => p.Name).Order());
    }

    /// <summary>FR-010: the owner reads their habit with <c>ownedByCaller: true</c>.</summary>
    [Fact]
    public async Task The_owner_reads_their_habit()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner, "exercise", "team-shared");

        using var response = await factory.SendAsync(owner, HttpMethod.Get, $"{Path}/{habit.Id}");
        var body = await HabitFactory.AssertMatchesContract(response, "getHabit");

        Assert.Equal(habit.Id, body.GetProperty("id").GetGuid());
        Assert.True(body.GetProperty("ownedByCaller").GetBoolean());
        Assert.False(body.TryGetProperty("ownerId", out _));
    }

    /// <summary>US1-3: editing changes the name, clears the description with an empty value and changes visibility.</summary>
    [Fact]
    public async Task Edit_changes_name_description_and_visibility()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner, description: factory.NewDescription());
        var renamed = factory.NewName("Renamed");

        using var response = await factory.SendAsync(owner, HttpMethod.Put, $"{Path}/{habit.Id}",
            new { name = renamed, description = "", visibility = "team-shared" });
        var body = await HabitFactory.AssertMatchesContract(response, "updateHabit");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(renamed, body.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("description").ValueKind);
        Assert.Equal("team-shared", body.GetProperty("visibility").GetString());
    }

    /// <summary>US1-4: a different activity type is a 400 on <c>activityType</c>; the same one is accepted.</summary>
    [Fact]
    public async Task Edit_refuses_a_different_activity_type_and_accepts_the_same()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner, "sleep");

        using var changed = await factory.SendAsync(owner, HttpMethod.Put, $"{Path}/{habit.Id}",
            new { name = habit.Name, visibility = "private", activityType = "exercise" });
        using var same = await factory.SendAsync(owner, HttpMethod.Put, $"{Path}/{habit.Id}",
            new { name = habit.Name, visibility = "private", activityType = "sleep" });

        var problem = await HabitFactory.AssertMatchesContract(changed, "updateHabit");
        Assert.Equal(HttpStatusCode.BadRequest, changed.StatusCode);
        Assert.Equal("The activity type can't be changed.", problem.GetProperty("errors").GetProperty("activityType")[0].GetString());
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal("sleep", (await HabitFactory.ReadAsync<HabitDto>(same)).ActivityType);
    }

    /// <summary>An archived habit refuses edits with 409.</summary>
    [Fact]
    public async Task Edit_of_an_archived_habit_is_a_conflict()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner);
        await factory.SetStatusAsync(owner, habit.Id, "archived");

        using var response = await factory.SendAsync(owner, HttpMethod.Put, $"{Path}/{habit.Id}", new { name = habit.Name, visibility = "private" });
        await HabitFactory.AssertMatchesContract(response, "updateHabit");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    /// <summary>FR-006: active and completed habits archive; repeating it is 200 with no new event.</summary>
    [Fact]
    public async Task Archive_from_active_and_completed_and_repeat_is_a_no_op()
    {
        var owner = TestMembers.Create(factory);
        var active = await factory.CreateHabitAsync(owner);
        var completed = await factory.CreateHabitAsync(owner);
        await factory.SetStatusAsync(owner, completed.Id, "completed");

        var archived = await factory.SetStatusAsync(owner, active.Id, "archived");
        var archivedCompleted = await factory.SetStatusAsync(owner, completed.Id, "archived");
        await factory.Bus.WaitForAsync(all => all.Count(e => e.DetailType == "HabitArchived" && e.Detail.Contains(active.Id.ToString(), StringComparison.Ordinal)) == 1, TimeSpan.FromSeconds(10));

        using var repeat = await factory.SendAsync(owner, HttpMethod.Put, $"{Path}/{active.Id}/status", new { status = "archived" });
        await HabitFactory.AssertMatchesContract(repeat, "setHabitStatus");
        await Task.Delay(500, TestContext.Current.CancellationToken);

        Assert.Equal("archived", archived.Status);
        Assert.NotNull(archived.ArchivedAt);
        Assert.Equal("archived", archivedCompleted.Status);
        Assert.NotNull(archivedCompleted.CompletedOn);
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Single(factory.Bus.Entries, e => e.DetailType == "HabitArchived" && e.Detail.Contains(active.Id.ToString(), StringComparison.Ordinal));
    }

    /// <summary>FR-013: another member's habit answers 404 for read, edit and status, exactly like a missing one.</summary>
    [Fact]
    public async Task Another_members_habit_is_not_found()
    {
        var owner = TestMembers.Create(factory);
        var stranger = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner, visibility: "team-shared");

        using var read = await factory.SendAsync(stranger, HttpMethod.Get, $"{Path}/{habit.Id}");
        using var edit = await factory.SendAsync(stranger, HttpMethod.Put, $"{Path}/{habit.Id}", new { name = "Taken over", visibility = "private" });
        using var status = await factory.SendAsync(stranger, HttpMethod.Put, $"{Path}/{habit.Id}/status", new { status = "archived" });
        using var missing = await factory.SendAsync(stranger, HttpMethod.Get, $"{Path}/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, edit.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        var problem = await HabitFactory.AssertMatchesContract(read, "getHabit");
        var missingProblem = await HabitFactory.AssertMatchesContract(missing, "getHabit");
        Assert.Equal(missingProblem.GetProperty("title").GetString(), problem.GetProperty("title").GetString());
        Assert.False(problem.TryGetProperty("detail", out _));
    }

    /// <summary>FR-011: a teammate reads a shared habit with <c>ownedByCaller: false</c> and gets 403 for writes.</summary>
    [Fact]
    public async Task A_teammate_reads_a_shared_habit_and_cannot_change_it()
    {
        var owner = TestMembers.Create(factory);
        var teammate = TestMembers.TeammateOf(factory, owner);
        var habit = await factory.CreateHabitAsync(owner, visibility: "team-shared");

        using var read = await factory.SendAsync(teammate, HttpMethod.Get, $"{Path}/{habit.Id}");
        using var edit = await factory.SendAsync(teammate, HttpMethod.Put, $"{Path}/{habit.Id}", new { name = "Mine now", visibility = "private" });
        using var status = await factory.SendAsync(teammate, HttpMethod.Put, $"{Path}/{habit.Id}/status", new { status = "archived" });

        var body = await HabitFactory.AssertMatchesContract(read, "getHabit");
        Assert.False(body.GetProperty("ownedByCaller").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, status.StatusCode);
        await HabitFactory.AssertMatchesContract(edit, "updateHabit");
    }

    /// <summary>FR-008: the 51st active habit is refused with 409; archived habits don't count.</summary>
    [Fact]
    public async Task The_51st_active_habit_is_a_conflict()
    {
        var owner = TestMembers.Create(factory);
        await SeedActiveHabitsAsync(owner, Habit.ActiveLimit);

        using var response = await factory.SendAsync(owner, HttpMethod.Post, Path, new { name = factory.NewName(), activityType = "sleep" });
        var body = await HabitFactory.AssertMatchesContract(response, "createHabit");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(CreateHabitHandler.ActiveLimitDetail, body.GetProperty("detail").GetString());
    }

    /// <summary>FR-008, research R7: two simultaneous creates at 49 active habits leave exactly 50.</summary>
    [Fact]
    public async Task Two_simultaneous_creates_at_49_leave_exactly_50()
    {
        var owner = TestMembers.Create(factory);
        await SeedActiveHabitsAsync(owner, Habit.ActiveLimit - 1);

        var responses = await Task.WhenAll(
            factory.SendAsync(owner, HttpMethod.Post, Path, new { name = factory.NewName(), activityType = "sleep" }),
            factory.SendAsync(owner, HttpMethod.Post, Path, new { name = factory.NewName(), activityType = "sleep" }));
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        var active = await factory.WithDbAsync(db => Task.FromResult(db.Habits.Count(h => h.OwnerId == owner.UserId && h.Status == HabitStatus.Active)));
        Assert.Equal(Habit.ActiveLimit, active);
    }

    /// <summary>
    /// FR-008, research R7: twenty members of one team creating a habit at the same moment all get
    /// 201. Their active-limit checks don't overlap, but Postgres's serializable predicate locks cover
    /// whole index pages, so on a small table they still abort one another and must be retried until
    /// each commits.
    /// </summary>
    [Fact]
    public async Task Twenty_members_creating_at_once_all_succeed()
    {
        var teamId = Guid.NewGuid();
        var members = Enumerable.Range(0, 20).Select(_ => TestMembers.Create(factory, teamId)).ToList();

        var responses = await Task.WhenAll(members.Select(m =>
            factory.SendAsync(m, HttpMethod.Post, Path, new { name = factory.NewName(), activityType = "hydration" })));
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
    }

    /// <summary>
    /// Research R7: a change saved after another request changed the same habit loses with a
    /// concurrency conflict (409), because the row's <c>xmin</c> moved.
    /// </summary>
    [Fact]
    public async Task A_concurrent_edit_and_archive_end_with_one_conflict()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner);

        await using var scope = factory.Services.CreateAsyncScope();
        var loaded = await scope.ServiceProvider.GetRequiredService<IHabitRepository>().FindAsync(habit.Id, TestContext.Current.CancellationToken);
        await factory.SetStatusAsync(owner, habit.Id, "archived");

        loaded!.Edit(HabitName.Create("Late edit"), null, Visibility.Private, DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            scope.ServiceProvider.GetRequiredService<IHabitUnitOfWork>().SaveAsync(TestContext.Current.CancellationToken));
    }

    #endregion

    #region Private methods

    /// <summary>The IDs of a page's items, in order.</summary>
    private static List<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();

    /// <summary>The IDs the owner's search for <paramref name="q"/> returns.</summary>
    private async Task<List<Guid>> SearchAsync(TestMember owner, string q)
    {
        using var response = await factory.SendAsync(owner, HttpMethod.Get, $"{Path}?q={Uri.EscapeDataString(q)}");
        return Ids(await HabitFactory.AssertMatchesContract(response, "listOwnHabits"));
    }

    /// <summary>Inserts <paramref name="count"/> active habits for <paramref name="owner"/> directly.</summary>
    private Task SeedActiveHabitsAsync(TestMember owner, int count) => factory.WithDbAsync(async db =>
    {
        for (var i = 0; i < count; i++)
        {
            var habit = Habit.Create(owner.UserId, owner.TeamId, HabitName.Create(factory.NewName()), null, ActivityType.Sleep, Visibility.Private, factory.Clock.GetUtcNow());
            habit.ClearDomainEvents();
            db.Habits.Add(habit);
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    });

    #endregion
}
