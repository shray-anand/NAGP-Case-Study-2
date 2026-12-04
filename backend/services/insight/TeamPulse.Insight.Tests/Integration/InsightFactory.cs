using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Insight.Tests.Integration;

// One DynamoDB Local container for the whole assembly; each test class creates its own two tables.
[assembly: AssemblyFixture(typeof(DynamoDbContainerFixture))]

namespace TeamPulse.Insight.Tests.Integration;

/// <summary>
/// Hosts the Insight service against its own <c>insight-user-daily</c> and <c>insight-team-daily</c>
/// tables in the assembly's DynamoDB Local container (task T010), with a <see cref="ShiftableClock"/> as
/// the service's clock. There is no Postgres: Insight owns no relational database (research R2).
/// Disposal fails if any captured log entry holds a registered sensitive value (FR-032).
/// </summary>
public sealed class InsightFactory : TeamPulseFactory<Program>, IAsyncLifetime
{
    #region Constants and fields

    /// <summary>The caller's own analytics, relative to the host.</summary>
    public const string MinePath = "/api/insights/me";

    /// <summary>The Insight OpenAPI contract, loaded once.</summary>
    private static readonly Lazy<ContractSchema> Contract = new(() => ContractSchema.Load("insight"));

    /// <summary>Whether the privacy scan has run.</summary>
    private bool _scanned;

    #endregion

    #region Constructors

    /// <summary>A factory with fresh tables, as an xUnit class fixture.</summary>
    /// <param name="dynamo">The assembly's DynamoDB Local container.</param>
    public InsightFactory(DynamoDbContainerFixture dynamo)
    {
        Dynamo = dynamo;
    }

    #endregion

    #region Properties

    /// <summary>The assembly's DynamoDB Local container.</summary>
    public DynamoDbContainerFixture Dynamo { get; }

    /// <summary>This factory's member table, created by <see cref="InitializeAsync"/>.</summary>
    public string? UserTable { get; private set; }

    /// <summary>This factory's team table, created by <see cref="InitializeAsync"/>.</summary>
    public string? TeamTable { get; private set; }

    /// <summary>The service's clock: noon UTC today, advancing in real time, shiftable by whole days.</summary>
    public ShiftableClock Clock { get; } = new();

    /// <summary>The service's UTC date, with the clock's shift.</summary>
    public DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().UtcDateTime);

    /// <summary>The values that must never appear in a log entry.</summary>
    public SensitiveValueScan Scan { get; } = new();

    #endregion

    #region Public methods

    /// <summary>Creates this factory's two tables before the first test.</summary>
    /// <returns>A task that completes when both exist.</returns>
    public async ValueTask InitializeAsync()
    {
        UserTable ??= await Dynamo.CreateTableAsync("insight-user-daily");
        TeamTable ??= await Dynamo.CreateTableAsync("insight-team-daily");
    }

    /// <summary>A day relative to the service's UTC date.</summary>
    /// <param name="days">Days after today; negative for earlier.</param>
    /// <returns>The date.</returns>
    public DateOnly Day(int days) => Today.AddDays(days);

    /// <summary>A day relative to the service's UTC date, as <c>YYYY-MM-DD</c>.</summary>
    /// <param name="days">Days after today; negative for earlier.</param>
    /// <returns>The date text.</returns>
    public string DayText(int days) => Text(Day(days));

    /// <summary>A date as <c>YYYY-MM-DD</c>.</summary>
    /// <param name="day">The date.</param>
    /// <returns>The date text.</returns>
    public static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The query string of a range ending <paramref name="toDays"/> after today.</summary>
    /// <param name="fromDays">The first day, in days after today.</param>
    /// <param name="toDays">The last day, in days after today.</param>
    /// <param name="activityType">The filter, or null.</param>
    /// <returns><c>?today=…&amp;from=…&amp;to=…</c>, plus the filter.</returns>
    public string Range(int fromDays, int toDays = 0, string? activityType = null) =>
        $"?today={DayText(0)}&from={DayText(fromDays)}&to={DayText(toDays)}" + (activityType is null ? string.Empty : $"&activityType={activityType}");

    /// <summary>The team analytics path of <paramref name="teamId"/>.</summary>
    /// <param name="teamId">The team.</param>
    /// <returns>The relative path.</returns>
    public static string TeamPath(Guid teamId) => $"/api/insights/teams/{teamId:D}";

    /// <summary>Sends a GET as <paramref name="member"/>.</summary>
    /// <param name="member">The caller, or null for an anonymous request.</param>
    /// <param name="path">The relative path with its query.</param>
    /// <param name="correlationId">The <c>X-Correlation-ID</c>, or null.</param>
    /// <returns>The response, which the caller disposes.</returns>
    public async Task<HttpResponseMessage> GetAsync(TestMember? member, string path, string? correlationId = null)
    {
        using var client = CreateClient();
        if (member is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member.Token);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (correlationId is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-ID", correlationId);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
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

    #endregion

    #region Protected methods

    /// <summary>Points both stores at this factory's tables, then swaps in the shiftable clock.</summary>
    /// <param name="builder">The host builder.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.ConfigureWebHost(builder);
        var settings = new Dictionary<string, string?>
        {
            ["UserDaily:ServiceUrl"] = Dynamo.ServiceUrl,
            ["UserDaily:TableName"] = UserTable ?? throw new InvalidOperationException("The tables aren't created yet."),
            // Generous: every test class shares one DynamoDB Local container. StoreOutageTests sets its own.
            ["UserDaily:TimeoutMs"] = "10000",
            ["TeamDaily:ServiceUrl"] = Dynamo.ServiceUrl,
            ["TeamDaily:TableName"] = TeamTable,
            ["TeamDaily:TimeoutMs"] = "10000",
        };
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(settings));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    /// <summary>Disposes the host, then runs the privacy scan once over the logs.</summary>
    /// <param name="disposing">True when called from <c>Dispose</c>.</param>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && !_scanned)
        {
            _scanned = true;
            Scan.AssertClean(Logs.Entries, []);
        }
    }

    #endregion
}
