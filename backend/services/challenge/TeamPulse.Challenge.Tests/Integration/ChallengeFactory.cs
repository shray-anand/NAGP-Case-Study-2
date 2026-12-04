using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Amazon.DynamoDBv2.Model;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Challenges.Infrastructure.Persistence;
using TeamPulse.Challenges.Tests.Integration;

// One Postgres container and one DynamoDB Local container for the whole assembly; each test class
// creates its own database and its own progress table.
[assembly: AssemblyFixture(typeof(PostgresContainerFixture))]
[assembly: AssemblyFixture(typeof(DynamoDbContainerFixture))]

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// Hosts the Challenge service against its own database in the assembly's Postgres container and its
/// own <c>challenge-progress</c> table in the assembly's DynamoDB Local container (tasks T012, research
/// R16), with a <see cref="RecordingEventBus"/> in place of EventBridge, a <see cref="ShiftableClock"/>
/// tests can move by whole days, and a shortened outbox poll and backoff. Disposal fails if any captured
/// log entry or recorded event holds a registered sensitive value (FR-032, SC-007).
/// </summary>
public sealed class ChallengeFactory : TeamPulseFactory<Program>, IAsyncLifetime
{
    #region Constants and fields

    /// <summary>The challenge list, relative to the host.</summary>
    public const string ChallengesPath = "/api/challenges";

    /// <summary>The badge collection, relative to the host.</summary>
    public const string BadgesPath = "/api/challenges/badges";

    /// <summary>The Challenge OpenAPI contract, loaded once.</summary>
    private static readonly Lazy<ContractSchema> Contract = new(() => ContractSchema.Load("challenge"));

    /// <summary>The web defaults, for reading bodies.</summary>
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The assembly's Postgres container.</summary>
    private readonly PostgresContainerFixture _postgres;

    /// <summary>Whether the privacy scan has run.</summary>
    private bool _scanned;

    #endregion

    #region Constructors

    /// <summary>A factory with a fresh database and progress table, as an xUnit class fixture.</summary>
    /// <param name="postgres">The assembly's Postgres container.</param>
    /// <param name="dynamo">The assembly's DynamoDB Local container.</param>
    public ChallengeFactory(PostgresContainerFixture postgres, DynamoDbContainerFixture dynamo)
    {
        _postgres = postgres;
        Dynamo = dynamo;
    }

    #endregion

    #region Properties

    /// <summary>This factory's database, created by <see cref="InitializeAsync"/>.</summary>
    public TestDatabase? Database { get; private set; }

    /// <summary>The assembly's DynamoDB Local container.</summary>
    public DynamoDbContainerFixture Dynamo { get; }

    /// <summary>This factory's progress table, created by <see cref="InitializeAsync"/>.</summary>
    public string? ProgressTable { get; private set; }

    /// <summary>The fake bus every published event lands on.</summary>
    public RecordingEventBus Bus { get; } = new();

    /// <summary>The service's clock: noon UTC today, advancing in real time, shiftable by whole days.</summary>
    public ShiftableClock Clock { get; } = new();

    /// <summary>The service's UTC date, with the clock's shift.</summary>
    public DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);

    /// <summary>The values that must never appear in a log entry or an event.</summary>
    public SensitiveValueScan Scan { get; } = new();

    #endregion

    #region Public methods

    /// <summary>Creates this factory's database and progress table before the first test.</summary>
    /// <returns>A task that completes when both exist.</returns>
    public async ValueTask InitializeAsync()
    {
        Database ??= await TestDatabase.CreateAsync(_postgres, "challenge");
        ProgressTable ??= await Dynamo.CreateTableAsync("challenge-progress");
    }

    /// <summary>A day relative to the service's UTC date, as <c>YYYY-MM-DD</c>.</summary>
    /// <param name="days">Days after today; negative for earlier.</param>
    /// <returns>The date text.</returns>
    public string DayText(int days) => Text(Today.AddDays(days));

    /// <summary>A date as <c>YYYY-MM-DD</c>.</summary>
    /// <param name="day">The date.</param>
    /// <returns>The date text.</returns>
    public static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A fresh challenge name, registered as sensitive.</summary>
    /// <param name="prefix">The readable part.</param>
    /// <returns>The name.</returns>
    public string NewName(string prefix = "January Move") => Scan.Register($"{prefix} {Suffix()}");

    /// <summary>A fresh description, registered as sensitive.</summary>
    /// <returns>The description.</returns>
    public string NewDescription() => Scan.Register($"Walk to every meeting this month {Suffix()}");

    /// <summary>Sends a request as <paramref name="member"/>, with an optional JSON body and correlation ID.</summary>
    /// <param name="member">The caller, or null for an anonymous request.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The relative path.</param>
    /// <param name="body">The JSON body, or null.</param>
    /// <param name="correlationId">The <c>X-Correlation-ID</c>, or null.</param>
    /// <returns>The response, which the caller disposes.</returns>
    public async Task<HttpResponseMessage> SendAsync(TestMember? member, HttpMethod method, string path, object? body = null, string? correlationId = null)
    {
        using var client = CreateClient();
        if (member is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member.Token);
        }

        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: Web);
        }

        if (correlationId is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-ID", correlationId);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>The create body for an exercise challenge, with fresh, registered text.</summary>
    /// <param name="startInDays">The start, in days after today.</param>
    /// <param name="days">The number of days, counting both ends.</param>
    /// <param name="target">The target.</param>
    /// <param name="activityType">The activity type.</param>
    /// <returns>The body.</returns>
    public Dictionary<string, object?> NewChallengeBody(int startInDays = 0, int days = 30, int target = 2, string activityType = "exercise") => new()
    {
        ["name"] = NewName(),
        ["description"] = NewDescription(),
        ["activityType"] = activityType,
        ["startDate"] = DayText(startInDays),
        ["endDate"] = DayText(startInDays + days - 1),
        ["target"] = target,
    };

    /// <summary>Creates a challenge as <paramref name="admin"/> and returns it.</summary>
    /// <param name="admin">An administrator.</param>
    /// <param name="startInDays">The start, in days after today.</param>
    /// <param name="days">The number of days, counting both ends.</param>
    /// <param name="target">The target.</param>
    /// <param name="activityType">The activity type.</param>
    /// <returns>The created challenge.</returns>
    public async Task<ChallengeDto> CreateChallengeAsync(
        TestMember admin, int startInDays = 0, int days = 30, int target = 2, string activityType = "exercise")
    {
        using var response = await SendAsync(
            admin, HttpMethod.Post, $"{ChallengesPath}?today={DayText(0)}", NewChallengeBody(startInDays, days, target, activityType));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<ChallengeDto>(response);
    }

    /// <summary>Joins a challenge as <paramref name="member"/> on the service's today.</summary>
    /// <param name="member">The member.</param>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="correlationId">The <c>X-Correlation-ID</c>, or null.</param>
    /// <returns>The response, which the caller disposes.</returns>
    public Task<HttpResponseMessage> JoinAsync(TestMember member, Guid challengeId, string? correlationId = null) =>
        SendAsync(member, HttpMethod.Put, $"{ChallengesPath}/{challengeId}/enrollment?today={DayText(0)}", correlationId: correlationId);

    /// <summary>Reads a JSON body with the web defaults.</summary>
    /// <typeparam name="T">The body type.</typeparam>
    /// <param name="response">The response.</param>
    /// <returns>The body.</returns>
    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return (await response.Content.ReadFromJsonAsync<T>(Web, TestContext.Current.CancellationToken))!;
    }

    /// <summary>Reads the body, checks it against the contract for <paramref name="operationId"/> and the status, and returns it.</summary>
    /// <param name="response">The response.</param>
    /// <param name="operationId">The contract operation.</param>
    /// <returns>The body.</returns>
    public static async Task<JsonElement> AssertMatchesContract(HttpResponseMessage response, string operationId)
    {
        ArgumentNullException.ThrowIfNull(response);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(text);
        var body = document.RootElement.Clone();
        var differences = Contract.Value.Check(operationId, (int)response.StatusCode, body);
        Assert.True(
            differences.Count == 0,
            $"{operationId} {(int)response.StatusCode} doesn't match the contract:\n{string.Join('\n', differences)}\nBody: {text}");
        return body;
    }

    /// <summary>Checks a recorded event against its contracts and returns its envelope (FR-030).</summary>
    /// <param name="entry">The recorded entry.</param>
    /// <returns>The envelope.</returns>
    public static JsonElement AssertEventMatchesContract(BusEntry entry) => EventAssertions.AssertEventMatchesContract(entry);

    /// <summary>Runs <paramref name="action"/> against a context in its own scope and returns its result.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">The action.</param>
    /// <returns>The action's result.</returns>
    public async Task<T> WithDbAsync<T>(Func<ChallengeDbContext, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ChallengeDbContext>());
    }

    /// <summary>
    /// Writes a <c>MemberProgress</c> item as <c>challenge-processor</c> would (data-model.md section 6),
    /// plus a member lock and a day status in the same partition that every read must skip.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <param name="challenge">The challenge.</param>
    /// <param name="countedDates">The counted days.</param>
    /// <returns>A task that completes when the items are written.</returns>
    public Task SeedProgressAsync(TestMember member, ChallengeDto challenge, IReadOnlyList<DateOnly> countedDates)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentNullException.ThrowIfNull(countedDates);
        var counted = countedDates.Count;
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = UserPartition(member.UserId) },
            ["sk"] = new() { S = "PROGRESS#" + Id(challenge.Id) },
            ["challengeId"] = new() { S = Id(challenge.Id) },
            ["teamId"] = new() { S = Id(member.TeamId) },
            ["activityType"] = new() { S = challenge.ActivityType },
            ["startDate"] = new() { S = Text(challenge.StartDate) },
            ["endDate"] = new() { S = Text(challenge.EndDate) },
            ["joinedOn"] = new() { S = Text(challenge.StartDate) },
            ["target"] = Number(challenge.Target),
            ["countedDays"] = Number(counted),
            ["percentComplete"] = Number(100 * Math.Min(counted, challenge.Target) / challenge.Target),
            ["version"] = Number(1),
            ["updatedAt"] = new() { S = Clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture) },
        };
        if (counted > 0)
        {
            item["countedDates"] = new() { SS = countedDates.Select(Text).ToList() };
        }

        if (counted >= challenge.Target)
        {
            item["reachedTargetOn"] = new() { S = Text(countedDates.Order().ElementAt(challenge.Target - 1)) };
        }

        return Dynamo.PutItemsAsync(RequiredTable(), [item, Lock(member), Day(member, challenge.ActivityType)]);
    }

    /// <summary>Writes a <c>TeamStanding</c> item as <c>challenge-processor</c> would (data-model.md section 7).</summary>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="teamId">The team.</param>
    /// <param name="target">The challenge's target.</param>
    /// <param name="participants">The number of participants.</param>
    /// <param name="score">The team's total counted days.</param>
    /// <param name="cappedDays">The team's counted days, each member capped at the target.</param>
    /// <returns>A task that completes when the item is written.</returns>
    public Task SeedStandingAsync(Guid challengeId, Guid teamId, int target, int participants, int score, int cappedDays)
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "CHALLENGE#" + Id(challengeId) },
            ["sk"] = new() { S = "TEAM#" + Id(teamId) },
            ["challengeId"] = new() { S = Id(challengeId) },
            ["teamId"] = new() { S = Id(teamId) },
            ["target"] = Number(target),
            ["participants"] = Number(participants),
            ["score"] = Number(score),
            ["cappedDays"] = Number(cappedDays),
            ["percentComplete"] = Number(100 * cappedDays / (participants * target)),
            ["version"] = Number(1),
            ["updatedAt"] = new() { S = Clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture) },
        };
        return Dynamo.PutItemsAsync(RequiredTable(), [item]);
    }

    /// <summary>Writes a <c>BadgeAward</c> item as <c>challenge-processor</c> would (data-model.md section 8).</summary>
    /// <param name="member">The member.</param>
    /// <param name="badgeId">The badge's slug.</param>
    /// <param name="awardedOn">The day it was earned.</param>
    /// <returns>A task that completes when the item is written.</returns>
    public Task SeedBadgeAsync(TestMember member, string badgeId, DateOnly awardedOn)
    {
        ArgumentNullException.ThrowIfNull(member);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = UserPartition(member.UserId) },
            ["sk"] = new() { S = "BADGE#" + badgeId },
            ["badgeId"] = new() { S = badgeId },
            ["awardedOn"] = new() { S = Text(awardedOn) },
            ["eventId"] = new() { S = Id(Guid.NewGuid()) },
            ["awardedAt"] = new() { S = Clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture) },
        };
        return Dynamo.PutItemsAsync(RequiredTable(), [item]);
    }

    #endregion

    #region Protected methods

    /// <summary>
    /// Adds the database and progress-store settings, a short outbox poll and backoff, then swaps in the
    /// recording bus and the shiftable clock.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.ConfigureWebHost(builder);
        var database = Database ?? throw new InvalidOperationException("The database isn't created yet.");
        var settings = new Dictionary<string, string?>(database.Settings)
        {
            ["Outbox:PollIntervalMs"] = "200",
            ["Outbox:MaxBackoffMs"] = "1000",
            // The recording bus replaces the client; this only satisfies the settings validation.
            ["Events:ServiceUrl"] = "http://bus.invalid",
            ["Progress:ServiceUrl"] = Dynamo.ServiceUrl,
            ["Progress:TableName"] = RequiredTable(),
            // Generous: every test class shares one DynamoDB Local container. ProgressStoreOutageTests
            // sets its own short timeout.
            ["Progress:TimeoutMs"] = "10000",
        };
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(settings));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEventBusClient>();
            services.AddSingleton<IEventBusClient>(Bus);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    /// <summary>Disposes the host, then runs the SC-007 scan once over the logs and the recorded events.</summary>
    /// <param name="disposing">True when called from <c>Dispose</c>.</param>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && !_scanned)
        {
            _scanned = true;
            Scan.AssertClean(Logs.Entries, Bus.Entries);
        }
    }

    #endregion

    #region Private methods

    /// <summary>The progress table, which must exist.</summary>
    private string RequiredTable() => ProgressTable ?? throw new InvalidOperationException("The progress table hasn't been created yet.");

    /// <summary>A member's partition key.</summary>
    private static string UserPartition(Guid userId) => "USER#" + Id(userId);

    /// <summary>A UUID as text.</summary>
    private static string Id(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>A number attribute.</summary>
    private static AttributeValue Number(int value) => new() { N = value.ToString(CultureInfo.InvariantCulture) };

    /// <summary>A member lock item (data-model.md section 4).</summary>
    private static Dictionary<string, AttributeValue> Lock(TestMember member) => new()
    {
        ["pk"] = new() { S = UserPartition(member.UserId) },
        ["sk"] = new() { S = "MEMBER" },
        ["version"] = Number(1),
    };

    /// <summary>A day status item (data-model.md section 5).</summary>
    private Dictionary<string, AttributeValue> Day(TestMember member, string activityType) => new()
    {
        ["pk"] = new() { S = UserPartition(member.UserId) },
        ["sk"] = new() { S = $"DAY#{activityType}#{DayText(0)}#{Id(Guid.NewGuid())}" },
        ["status"] = new() { S = "done" },
        ["changedAt"] = new() { S = Clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture) },
        ["eventId"] = new() { S = Id(Guid.NewGuid()) },
        ["expiresAt"] = Number(1_900_000_000),
    };

    /// <summary>Six random hex characters, so registered values are unique.</summary>
    private static string Suffix() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(3));

    #endregion
}
