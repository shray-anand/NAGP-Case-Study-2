using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Amazon.DynamoDBv2.Model;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Infrastructure.Persistence;
using TeamPulse.Tracking.Tests.Integration;

// One Postgres container and one DynamoDB Local container for the whole assembly; each test class
// creates its own database and its own streak table.
[assembly: AssemblyFixture(typeof(PostgresContainerFixture))]
[assembly: AssemblyFixture(typeof(DynamoDbContainerFixture))]

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>
/// Hosts Event Tracking against its own database in the assembly's Postgres container (research R15)
/// and its own streak table in the assembly's DynamoDB Local container (specs/004-event-pipeline-streaks
/// research R14), with <see cref="FakeHabitApi"/> in place of the Habit service, a <see cref="RecordingEventBus"/> in
/// place of EventBridge, a clock that starts at noon UTC today and advances in real time, and a
/// shortened outbox poll and backoff. Disposal fails if any captured log entry or recorded event holds a
/// registered sensitive value (SC-007).
/// </summary>
public sealed class TrackingFactory : TeamPulseFactory<Program>, IAsyncLifetime
{
    #region Constants and fields

    /// <summary>The entry list, relative to the host.</summary>
    public const string EntriesPath = "/api/tracking/entries";

    /// <summary>The lookup timeout in tests, the smallest allowed.</summary>
    public const int HabitTimeoutMs = 500;

    /// <summary>The Tracking OpenAPI contract, loaded once.</summary>
    private static readonly Lazy<ContractSchema> Contract = new(() => ContractSchema.Load("tracking"));

    /// <summary>The web defaults, for reading bodies.</summary>
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The streak list, relative to the host.</summary>
    public const string StreaksPath = "/api/tracking/streaks";

    /// <summary>The assembly's Postgres container.</summary>
    private readonly PostgresContainerFixture _postgres;

    /// <summary>Whether the privacy scan has run.</summary>
    private bool _scanned;

    #endregion

    #region Constructors

    /// <summary>A factory with a fresh database and streak table, as an xUnit class fixture.</summary>
    /// <param name="postgres">The assembly's Postgres container.</param>
    /// <param name="dynamo">The assembly's DynamoDB Local container.</param>
    public TrackingFactory(PostgresContainerFixture postgres, DynamoDbContainerFixture dynamo)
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

    /// <summary>This factory's streak table, created by <see cref="InitializeAsync"/>.</summary>
    public string? StreakTable { get; private set; }

    /// <summary>The fake bus every published event lands on.</summary>
    public RecordingEventBus Bus { get; } = new();

    /// <summary>The fake Habit service.</summary>
    public FakeHabitApi HabitApi { get; } = new();

    /// <summary>The service's clock: noon UTC today, advancing in real time.</summary>
    public AdvancingTimeProvider Clock { get; } = new(new DateTimeOffset(DateTime.UtcNow.Date.AddHours(12), TimeSpan.Zero));

    /// <summary>The service's UTC date.</summary>
    public DateOnly Today => DateOnly.FromDateTime(Clock.Start.UtcDateTime);

    /// <summary>The values that must never appear in a log entry or an event.</summary>
    public SensitiveValueScan Scan { get; } = new();

    #endregion

    #region Public methods

    /// <summary>Creates this factory's database and streak table before the first test.</summary>
    /// <returns>A task that completes when both exist.</returns>
    public async ValueTask InitializeAsync()
    {
        Database ??= await TestDatabase.CreateAsync(_postgres, "tracking");
        StreakTable ??= await Dynamo.CreateTableAsync("tracking-streaks");
    }

    /// <summary>
    /// Writes a Streak item as <c>streak-processor</c> would (specs/004-event-pipeline-streaks
    /// data-model.md section 1), plus a day-status item in the same partition that every read must skip.
    /// </summary>
    /// <param name="member">The habit owner.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="currentStreak">The processor's current streak.</param>
    /// <param name="longestStreak">The longest streak.</param>
    /// <param name="latestDoneDate">The latest done day, or null.</param>
    /// <returns>A task that completes when both items are written.</returns>
    public Task SeedStreakAsync(TestMember member, Guid habitId, int currentStreak, int longestStreak, DateOnly? latestDoneDate)
    {
        ArgumentNullException.ThrowIfNull(member);
        var partition = new AttributeValue { S = "USER#" + member.UserId.ToString("D", CultureInfo.InvariantCulture) };
        var habit = habitId.ToString("D", CultureInfo.InvariantCulture);
        var streak = new Dictionary<string, AttributeValue>
        {
            ["pk"] = partition,
            ["sk"] = new() { S = "STREAK#" + habit },
            ["userId"] = new() { S = member.UserId.ToString("D", CultureInfo.InvariantCulture) },
            ["teamId"] = new() { S = member.TeamId.ToString("D", CultureInfo.InvariantCulture) },
            ["habitId"] = new() { S = habit },
            ["currentStreak"] = new() { N = currentStreak.ToString(CultureInfo.InvariantCulture) },
            ["longestStreak"] = new() { N = longestStreak.ToString(CultureInfo.InvariantCulture) },
            ["version"] = new() { N = "1" },
            ["updatedAt"] = new() { S = Clock.Start.ToString("O", CultureInfo.InvariantCulture) },
        };
        if (latestDoneDate is { } latest)
        {
            streak["latestDoneDate"] = new() { S = latest.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
        }

        var day = new Dictionary<string, AttributeValue>
        {
            ["pk"] = partition,
            ["sk"] = new() { S = $"DAY#{habit}#{DayText(0)}" },
            ["status"] = new() { S = "done" },
            ["changedAt"] = new() { S = Clock.Start.ToString("O", CultureInfo.InvariantCulture) },
            ["eventId"] = new() { S = Guid.NewGuid().ToString("D", CultureInfo.InvariantCulture) },
        };
        var table = StreakTable ?? throw new InvalidOperationException("The streak table hasn't been created yet.");
        return Dynamo.PutItemsAsync(table, [streak, day]);
    }

    /// <summary>The path of one habit's streak, with <c>today</c> when given.</summary>
    /// <param name="habitId">The habit.</param>
    /// <param name="today">The member's day, or null to leave <c>today</c> out.</param>
    /// <returns>The relative path.</returns>
    public static string StreakPath(Guid habitId, string? today) =>
        today is null ? $"/api/tracking/habits/{habitId}/streak" : $"/api/tracking/habits/{habitId}/streak?today={today}";

    /// <summary>A day relative to the service's UTC date, as <c>YYYY-MM-DD</c>.</summary>
    /// <param name="days">Days after today; negative for earlier.</param>
    /// <returns>The date text.</returns>
    public string DayText(int days) => Today.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A habit owned by <paramref name="member"/> as the fake Habit answers it, created <paramref name="daysAgo"/> days ago.</summary>
    /// <param name="member">The caller the answer is for (the fake answers every caller the same).</param>
    /// <param name="activityType">The activity type.</param>
    /// <param name="daysAgo">How many days before the clock's start the habit was created.</param>
    /// <param name="ownedByCaller">Whether the caller owns it.</param>
    /// <param name="status">The habit's status.</param>
    /// <returns>The habit ID.</returns>
    public Guid NewHabit(TestMember member, string activityType = "hydration", int daysAgo = 30, bool ownedByCaller = true, string status = "active")
    {
        ArgumentNullException.ThrowIfNull(member);
        var habitId = Guid.NewGuid();
        var name = Scan.Register($"Habit name {Guid.NewGuid():N}");
        HabitApi.Habit(habitId, Clock.Start.AddDays(-daysAgo), ownedByCaller, status, activityType, name);
        return habitId;
    }

    /// <summary>The path of one day's entry.</summary>
    /// <param name="habitId">The habit.</param>
    /// <param name="day">The day.</param>
    /// <returns>The relative path.</returns>
    public static string EntryPath(Guid habitId, DateOnly day) =>
        $"/api/tracking/habits/{habitId}/entries/{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    /// <summary>Sends a request as <paramref name="member"/>, with an optional JSON body and correlation ID.</summary>
    /// <param name="member">The caller.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The relative path.</param>
    /// <param name="body">The JSON body, or null.</param>
    /// <param name="correlationId">The <c>X-Correlation-ID</c>, or null.</param>
    /// <param name="traceparent">A W3C <c>traceparent</c> to continue, or null.</param>
    /// <returns>The response, which the caller disposes.</returns>
    public async Task<HttpResponseMessage> SendAsync(
        TestMember member, HttpMethod method, string path, object? body = null, string? correlationId = null, string? traceparent = null)
    {
        ArgumentNullException.ThrowIfNull(member);
        using var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member.Token);
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: Web);
        }

        if (correlationId is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-ID", correlationId);
        }

        if (traceparent is not null)
        {
            request.Headers.TryAddWithoutValidation("traceparent", traceparent);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Logs a day through the API and returns the response.</summary>
    /// <param name="member">The caller.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="day">The day.</param>
    /// <param name="status">Done or missed.</param>
    /// <param name="correlationId">The <c>X-Correlation-ID</c>, or null.</param>
    /// <returns>The response, which the caller disposes.</returns>
    public Task<HttpResponseMessage> LogAsync(TestMember member, Guid habitId, DateOnly day, string status, string? correlationId = null) =>
        SendAsync(member, HttpMethod.Put, EntryPath(habitId, day), new { status }, correlationId);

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

    /// <summary>Checks a recorded event against its contracts and returns its envelope (FR-026).</summary>
    /// <param name="entry">The recorded entry.</param>
    /// <returns>The envelope.</returns>
    public static JsonElement AssertEventMatchesContract(BusEntry entry) => EventAssertions.AssertEventMatchesContract(entry);

    /// <summary>Runs <paramref name="action"/> against a context in its own scope and returns its result.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">The action.</param>
    /// <returns>The action's result.</returns>
    public async Task<T> WithDbAsync<T>(Func<TrackingDbContext, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TrackingDbContext>());
    }

    #endregion

    #region Protected methods

    /// <summary>
    /// Adds the database settings, the fake Habit address and the shortest timeout, a short outbox poll
    /// and backoff, then swaps in the fake Habit, the recording bus and the advancing clock.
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
            ["Events:ServiceUrl"] = "http://bus.invalid",
            ["HabitApi:BaseUrl"] = "http://habit.test",
            ["HabitApi:TimeoutMs"] = HabitTimeoutMs.ToString(CultureInfo.InvariantCulture),
            ["Streaks:ServiceUrl"] = Dynamo.ServiceUrl,
            ["Streaks:TableName"] = StreakTable ?? throw new InvalidOperationException("The streak table hasn't been created yet."),
            // Generous: every test class shares one DynamoDB Local container, and the SDK's first call
            // warms up slowly under load. StreakStoreOutageTests sets its own short timeout.
            ["Streaks:TimeoutMs"] = "10000",
        };
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(settings));
        builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient(nameof(IHabitLookup)).ConfigurePrimaryHttpMessageHandler(() => HabitApi);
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
}
