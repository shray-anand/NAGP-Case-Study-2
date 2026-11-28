using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Habits.Infrastructure.Persistence;
using TeamPulse.Habits.Tests.Integration;

// One Postgres container for the whole assembly; each test class creates its own database.
[assembly: AssemblyFixture(typeof(PostgresContainerFixture))]

namespace TeamPulse.Habits.Tests.Integration;

/// <summary>
/// Hosts the Habit service against its own database in the assembly's Postgres container
/// (research R15), with a <see cref="RecordingEventBus"/> in place of EventBridge, a clock that starts
/// at noon UTC today and advances in real time, and a shortened outbox poll and backoff.
/// </summary>
/// <remarks>
/// <b>Privacy (SC-007):</b> every habit name, description and token a test creates through the
/// helpers is registered with <see cref="Scan"/>. Disposal fails if any captured log entry or recorded
/// event contains one.
/// </remarks>
public sealed class HabitFactory : TeamPulseFactory<Program>, IAsyncLifetime
{
    #region Constants and fields

    /// <summary>The habits API, relative to the host.</summary>
    public const string HabitsPath = "/api/habits";

    /// <summary>The Habit OpenAPI contract, loaded once.</summary>
    private static readonly Lazy<ContractSchema> Contract = new(() => ContractSchema.Load("habit"));

    /// <summary>The web defaults, for reading bodies.</summary>
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The assembly's Postgres container.</summary>
    private readonly PostgresContainerFixture _postgres;

    /// <summary>Settings that replace the defaults; a null value removes the setting.</summary>
    private readonly Dictionary<string, string?> _overrides;

    /// <summary>Whether the privacy scan has run.</summary>
    private bool _scanned;

    #endregion

    #region Constructors

    /// <summary>A factory with a fresh database, as an xUnit class fixture.</summary>
    /// <param name="postgres">The assembly's container.</param>
    public HabitFactory(PostgresContainerFixture postgres)
        : this(postgres, database: null, bus: null, overrides: null)
    {
    }

    /// <summary>A factory against <paramref name="database"/>, or a fresh one when null.</summary>
    private HabitFactory(PostgresContainerFixture postgres, TestDatabase? database, RecordingEventBus? bus, IReadOnlyDictionary<string, string?>? overrides)
    {
        _postgres = postgres;
        Database = database;
        Bus = bus ?? new RecordingEventBus();
        _overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>());
    }

    #endregion

    #region Properties

    /// <summary>This factory's database, created by <see cref="InitializeAsync"/> when not given.</summary>
    public TestDatabase? Database { get; private set; }

    /// <summary>The fake bus every published event lands on.</summary>
    public RecordingEventBus Bus { get; }

    /// <summary>The service's clock: noon UTC today, advancing in real time.</summary>
    public AdvancingTimeProvider Clock { get; } = new(new DateTimeOffset(DateTime.UtcNow.Date.AddHours(12), TimeSpan.Zero));

    /// <summary>The values that must never appear in a log entry or an event.</summary>
    public SensitiveValueScan Scan { get; } = new();

    /// <summary>The assembly's container.</summary>
    public PostgresContainerFixture Postgres => _postgres;

    #endregion

    #region Public methods

    /// <summary>
    /// A second factory on an existing database, for restart and two-publisher tests. It gets its own
    /// bus unless <paramref name="bus"/> is given.
    /// </summary>
    /// <param name="postgres">The assembly's container.</param>
    /// <param name="database">The database to share.</param>
    /// <param name="bus">The bus to share, or null for a new one.</param>
    /// <param name="overrides">Settings that replace the defaults.</param>
    /// <returns>The factory, which the caller disposes.</returns>
    public static HabitFactory ForDatabase(
        PostgresContainerFixture postgres, TestDatabase database, RecordingEventBus? bus = null, IReadOnlyDictionary<string, string?>? overrides = null) =>
        new(postgres, database, bus, overrides);

    /// <summary>Creates this factory's database before the first test, unless one was given.</summary>
    /// <returns>A task that completes when the database exists.</returns>
    public async ValueTask InitializeAsync()
    {
        Database ??= await TestDatabase.CreateAsync(_postgres, "habit");
    }

    /// <summary>A unique habit name, registered as sensitive.</summary>
    /// <param name="prefix">A readable prefix.</param>
    /// <returns>The name.</returns>
    public string NewName(string prefix = "Drink water") => Scan.Register($"{prefix} {Suffix()}");

    /// <summary>A unique description, registered as sensitive.</summary>
    /// <returns>The description.</returns>
    public string NewDescription() => Scan.Register($"Eight glasses before dinner {Suffix()}");

    /// <summary>A client that sends <paramref name="member"/>'s token.</summary>
    /// <param name="member">The member, or null for an anonymous client.</param>
    /// <returns>The client, which the caller disposes.</returns>
    public HttpClient ClientFor(TestMember? member)
    {
        var client = CreateClient();
        if (member is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member.Token);
        }

        return client;
    }

    /// <summary>Sends a request as <paramref name="member"/>, with an optional JSON body and correlation ID.</summary>
    /// <param name="member">The caller.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">The relative path.</param>
    /// <param name="body">The JSON body, or null.</param>
    /// <param name="correlationId">The <c>X-Correlation-ID</c>, or null.</param>
    /// <returns>The response, which the caller disposes.</returns>
    public async Task<HttpResponseMessage> SendAsync(TestMember member, HttpMethod method, string path, object? body = null, string? correlationId = null)
    {
        using var client = ClientFor(member);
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

    /// <summary>Creates a habit through the API, asserts <c>201</c> and returns it.</summary>
    /// <param name="member">The owner.</param>
    /// <param name="activityType">The activity type.</param>
    /// <param name="visibility">The visibility, or null for the default.</param>
    /// <param name="name">The name; a fresh registered one when null.</param>
    /// <param name="description">The description, or null.</param>
    /// <returns>The new habit.</returns>
    public async Task<HabitDto> CreateHabitAsync(
        TestMember member, string activityType = "hydration", string? visibility = null, string? name = null, string? description = null)
    {
        var body = new Dictionary<string, string?>
        {
            ["name"] = name is null ? NewName() : Scan.Register(name),
            ["activityType"] = activityType,
        };
        if (visibility is not null)
        {
            body["visibility"] = visibility;
        }

        if (description is not null)
        {
            body["description"] = Scan.Register(description);
        }

        using var response = await SendAsync(member, HttpMethod.Post, HabitsPath, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<HabitDto>(response);
    }

    /// <summary>Sets a habit's status through the API, asserts <c>200</c> and returns it.</summary>
    /// <param name="member">The owner.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="status">Completed or archived.</param>
    /// <returns>The habit after the change.</returns>
    public async Task<HabitDto> SetStatusAsync(TestMember member, Guid habitId, string status)
    {
        using var response = await SendAsync(member, HttpMethod.Put, $"{HabitsPath}/{habitId}/status", new { status });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync<HabitDto>(response);
    }

    /// <summary>Reads a JSON body with the web defaults.</summary>
    /// <typeparam name="T">The body type.</typeparam>
    /// <param name="response">The response.</param>
    /// <returns>The body.</returns>
    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return (await response.Content.ReadFromJsonAsync<T>(Web, TestContext.Current.CancellationToken))!;
    }

    /// <summary>
    /// Reads the body, checks it against the contract's schema for <paramref name="operationId"/> and
    /// the response's status, and returns it (FR-026).
    /// </summary>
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

    /// <summary>Runs <paramref name="action"/> against a context in its own scope.</summary>
    /// <param name="action">The action.</param>
    /// <returns>A task that completes with the action.</returns>
    public async Task WithDbAsync(Func<HabitDbContext, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<HabitDbContext>());
    }

    /// <summary>Runs <paramref name="action"/> against a context in its own scope and returns its result.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="action">The action.</param>
    /// <returns>The action's result.</returns>
    public async Task<T> WithDbAsync<T>(Func<HabitDbContext, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<HabitDbContext>());
    }

    #endregion

    #region Protected methods

    /// <summary>
    /// Adds the database settings, a short outbox poll and backoff, and a placeholder bus endpoint, then
    /// swaps in the recording bus and the advancing clock.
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
        };
        foreach (var (key, value) in _overrides)
        {
            if (value is null)
            {
                settings.Remove(key);
            }
            else
            {
                settings[key] = value;
            }
        }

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

    /// <summary>A random six-character hex suffix that makes generated values unique.</summary>
    private static string Suffix() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(3));

    #endregion
}
