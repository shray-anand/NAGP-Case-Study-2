using System.Net;
using System.Text.Json;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// The challenge operations end to end (US1, FR-001 to FR-004, research R4): create with every field and
/// each field error, list with every filter, the order and paging, read, and delete with its refusals,
/// each body checked against <c>challenge.yaml</c>, and the log events of data-model.md section 16.
/// </summary>
public sealed class ChallengeEndpointTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Tests

    /// <summary>FR-001: <c>201</c> with every field, its <c>Location</c>, the derived values and no creator.</summary>
    [Fact]
    public async Task Create_returns_the_challenge()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var body = factory.NewChallengeBody(startInDays: 0, days: 30, target: 2);

        using var response = await factory.SendAsync(admin, HttpMethod.Post, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await ChallengeFactory.AssertMatchesContract(response, "createChallenge");
        var challenge = json.Deserialize<ChallengeDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal($"/api/challenges/{challenge.Id:D}", response.Headers.Location?.OriginalString);
        Assert.Equal(body["name"], challenge.Name);
        Assert.Equal(body["description"], challenge.Description);
        Assert.Equal("exercise", challenge.ActivityType);
        Assert.Equal(factory.Today, challenge.StartDate);
        Assert.Equal(factory.Today.AddDays(29), challenge.EndDate);
        Assert.Equal(2, challenge.Target);
        Assert.Equal("active", challenge.Status);
        Assert.Equal(factory.Today.AddDays(28), challenge.LastDayToJoin);
        Assert.False(challenge.Joined);
        Assert.True(challenge.CanJoin);
        Assert.False(json.TryGetProperty("createdBy", out _));
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "challenge_created" && Equals(e["challengeId"], challenge.Id));
    }

    /// <summary>An empty description is stored as none.</summary>
    [Fact]
    public async Task An_empty_description_is_none()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var body = factory.NewChallengeBody();
        body["description"] = "   ";

        using var response = await factory.SendAsync(admin, HttpMethod.Post, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}", body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null((await ChallengeFactory.ReadAsync<ChallengeDto>(response)).Description);
    }

    /// <summary>FR-002: each invalid field is a <c>400</c> naming that field, and nothing is created.</summary>
    [Fact]
    public async Task Each_invalid_field_is_named()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var cases = new (string Field, Action<Dictionary<string, object?>> Change)[]
        {
            ("name", b => b["name"] = "  "),
            ("description", b => b["description"] = new string('d', 501)),
            ("activityType", b => b["activityType"] = "walking"),
            ("startDate", b => b["startDate"] = factory.DayText(-2)),
            ("endDate", b => { b["startDate"] = factory.DayText(5); b["endDate"] = factory.DayText(4); }),
            ("endDate", b => { b["startDate"] = factory.DayText(0); b["endDate"] = factory.DayText(90); }),
            ("target", b => { b["endDate"] = factory.DayText(29); b["target"] = 31; }),
            ("target", b => b["target"] = 0),
        };
        var before = await CountAsync();

        foreach (var (field, change) in cases)
        {
            var body = factory.NewChallengeBody();
            change(body);
            using var response = await factory.SendAsync(admin, HttpMethod.Post, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}", body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await ChallengeFactory.AssertMatchesContract(response, "createChallenge");
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"no errors.{field}");
        }

        Assert.Equal(before, await CountAsync());
    }

    /// <summary>The target message names the challenge's number of days.</summary>
    [Fact]
    public async Task The_target_message_names_the_days()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var body = factory.NewChallengeBody(days: 30);
        body["target"] = 31;

        using var response = await factory.SendAsync(admin, HttpMethod.Post, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}", body);

        var problem = await ChallengeFactory.AssertMatchesContract(response, "createChallenge");
        Assert.Equal("Choose a target from 1 to 30 days.", problem.GetProperty("errors").GetProperty("target")[0].GetString());
    }

    /// <summary>A missing or out-of-range <c>today</c> is <c>errors.today</c> on every operation that takes it.</summary>
    [Fact]
    public async Task A_missing_or_wrong_today_is_named()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var challenge = await factory.CreateChallengeAsync(admin);
        var paths = new (HttpMethod Method, string Path, string Operation, object? Body)[]
        {
            (HttpMethod.Post, ChallengeFactory.ChallengesPath, "createChallenge", factory.NewChallengeBody()),
            (HttpMethod.Post, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(3)}", "createChallenge", factory.NewChallengeBody()),
            (HttpMethod.Get, ChallengeFactory.ChallengesPath, "listChallenges", null),
            (HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(-2)}", "listChallenges", null),
            (HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}", "getChallenge", null),
            (HttpMethod.Put, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/enrollment?today=tomorrow", "joinChallenge", null),
        };

        foreach (var (method, path, operation, body) in paths)
        {
            using var response = await factory.SendAsync(admin, method, path, body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await ChallengeFactory.AssertMatchesContract(response, operation);
            Assert.Equal("Send today's date from your device.", problem.GetProperty("errors").GetProperty("today")[0].GetString());
        }
    }

    /// <summary>
    /// FR-003, FR-004: the order is active, upcoming, ended; then start date, then ID. The status filter
    /// repeats, the activity type filters, and <c>from</c>/<c>to</c> keep overlapping challenges.
    /// </summary>
    [Fact]
    public async Task The_list_orders_and_filters()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        Guid ended;
        factory.Clock.ShiftDays(-20);
        try
        {
            ended = (await factory.CreateChallengeAsync(admin, startInDays: 0, days: 5, target: 1, activityType: "nutrition")).Id;
        }
        finally
        {
            factory.Clock.ShiftDays(0);
        }

        var upcomingLater = (await factory.CreateChallengeAsync(admin, startInDays: 9, days: 5, target: 1, activityType: "nutrition")).Id;
        var upcoming = (await factory.CreateChallengeAsync(admin, startInDays: 7, days: 5, target: 1, activityType: "nutrition")).Id;
        var active = (await factory.CreateChallengeAsync(admin, startInDays: 0, days: 10, target: 2, activityType: "nutrition")).Id;

        var all = await ListAsync(member, "activityType=nutrition&pageSize=100");
        Assert.Equal([active, upcoming, upcomingLater, ended], all.Select(c => c.Id));
        Assert.Equal(["active", "upcoming", "upcoming", "ended"], all.Select(c => c.Status));

        Assert.Equal([active, upcoming, upcomingLater], (await ListAsync(member, "activityType=nutrition&status=active&status=upcoming")).Select(c => c.Id));
        Assert.Equal([ended], (await ListAsync(member, "activityType=nutrition&status=ended")).Select(c => c.Id));
        Assert.Equal([active, upcoming], (await ListAsync(member, $"activityType=nutrition&from={factory.DayText(3)}&to={factory.DayText(8)}")).Select(c => c.Id));
        Assert.Equal([ended], (await ListAsync(member, $"activityType=nutrition&to={factory.DayText(-1)}")).Select(c => c.Id));
        Assert.DoesNotContain(await ListAsync(member, "activityType=exercise&pageSize=100"), c => c.Id == active);
    }

    /// <summary>Paging: <c>page</c>, <c>pageSize</c> and <c>total</c>, with a bad value named.</summary>
    [Fact]
    public async Task The_list_pages()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add((await factory.CreateChallengeAsync(admin, startInDays: 300 + i, days: 5, target: 1, activityType: "mindfulness")).Id);
        }

        var range = $"activityType=mindfulness&from={factory.DayText(300)}&to={factory.DayText(310)}";
        using var first = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}&{range}&pageSize=2");
        using var second = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}&{range}&pageSize=2&page=2");
        using var bad = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}&pageSize=101");

        var page1 = await ChallengeFactory.AssertMatchesContract(first, "listChallenges");
        var page2 = await ChallengeFactory.AssertMatchesContract(second, "listChallenges");
        Assert.Equal(3, page1.GetProperty("total").GetInt32());
        Assert.Equal(2, page1.GetProperty("items").GetArrayLength());
        Assert.Equal(1, page2.GetProperty("items").GetArrayLength());
        Assert.Equal(ids[2], page2.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.True((await ChallengeFactory.AssertMatchesContract(bad, "listChallenges")).GetProperty("errors").TryGetProperty("pageSize", out _));
    }

    /// <summary>FR-004: <c>joined=true</c> keeps the caller's joined challenges and <c>joined=false</c> the others.</summary>
    [Fact]
    public async Task The_joined_filter_is_the_callers_own()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var other = TestMembers.Create(factory);
        var joined = await factory.CreateChallengeAsync(admin, activityType: "hydration");
        var notJoined = await factory.CreateChallengeAsync(admin, activityType: "hydration");
        using var join = await factory.JoinAsync(member, joined.Id);
        Assert.Equal(HttpStatusCode.Created, join.StatusCode);

        var mine = await ListAsync(member, "activityType=hydration&joined=true&pageSize=100");
        var others = await ListAsync(member, "activityType=hydration&joined=false&pageSize=100");
        var theirs = await ListAsync(other, "activityType=hydration&joined=true&pageSize=100");

        Assert.Equal([joined.Id], mine.Select(c => c.Id));
        Assert.True(mine[0].Joined);
        Assert.Contains(others, c => c.Id == notJoined.Id);
        Assert.DoesNotContain(others, c => c.Id == joined.Id);
        Assert.Empty(theirs);
    }

    /// <summary><c>getChallenge</c>: the same fields; <c>404</c> for an unknown ID and for a route that isn't a UUID.</summary>
    [Fact]
    public async Task Get_returns_the_challenge_or_404()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory, role: "manager");
        var created = await factory.CreateChallengeAsync(admin, startInDays: 2, days: 10, target: 3);

        using var found = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{created.Id}?today={factory.DayText(0)}");
        using var unknown = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{Guid.NewGuid()}?today={factory.DayText(0)}");
        using var notUuid = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/january?today={factory.DayText(0)}");

        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        var body = await ChallengeFactory.AssertMatchesContract(found, "getChallenge");
        Assert.Equal(created with { Status = "upcoming" }, body.Deserialize<ChallengeDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        await ChallengeFactory.AssertMatchesContract(unknown, "getChallenge");
        Assert.Equal(HttpStatusCode.NotFound, notUuid.StatusCode);
    }

    /// <summary>FR-003: an empty challenge is deleted (<c>204</c>) and gone everywhere; an unknown one is <c>404</c>.</summary>
    [Fact]
    public async Task Delete_removes_an_empty_challenge()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var created = await factory.CreateChallengeAsync(admin, activityType: "sleep");

        using var deleted = await factory.SendAsync(admin, HttpMethod.Delete, $"{ChallengeFactory.ChallengesPath}/{created.Id}");
        using var again = await factory.SendAsync(admin, HttpMethod.Delete, $"{ChallengeFactory.ChallengesPath}/{created.Id}");
        using var read = await factory.SendAsync(admin, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{created.Id}?today={factory.DayText(0)}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        await ChallengeFactory.AssertMatchesContract(again, "deleteChallenge");
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.DoesNotContain(await ListAsync(admin, "activityType=sleep&pageSize=100"), c => c.Id == created.Id);
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "challenge_deleted" && Equals(e["challengeId"], created.Id));
        Assert.DoesNotContain(factory.Bus.Entries, e => e.Detail.Contains(created.Id.ToString(), StringComparison.Ordinal));
    }

    /// <summary>FR-003, clarification Q4: once anybody has joined, delete is <c>409</c> with the readable detail.</summary>
    [Fact]
    public async Task Delete_is_refused_once_anybody_joined()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var created = await factory.CreateChallengeAsync(admin);
        using var join = await factory.JoinAsync(member, created.Id);

        using var refused = await factory.SendAsync(admin, HttpMethod.Delete, $"{ChallengeFactory.ChallengesPath}/{created.Id}");

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = await ChallengeFactory.AssertMatchesContract(refused, "deleteChallenge");
        Assert.Equal("People have joined this challenge, so it can't be deleted.", problem.GetProperty("detail").GetString());
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "challenge_delete_refused" && Equals(e["challengeId"], created.Id));
    }

    #endregion

    #region Private methods

    /// <summary>The number of challenges in the database.</summary>
    private Task<int> CountAsync() => factory.WithDbAsync(db => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(db.Challenges, TestContext.Current.CancellationToken));

    /// <summary>The list for <paramref name="member"/> with <paramref name="query"/>, checked against the contract.</summary>
    private async Task<List<ChallengeDto>> ListAsync(TestMember member, string query)
    {
        using var response = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}&{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var page = await ChallengeFactory.AssertMatchesContract(response, "listChallenges");
        return page.GetProperty("items").Deserialize<List<ChallengeDto>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    #endregion
}
