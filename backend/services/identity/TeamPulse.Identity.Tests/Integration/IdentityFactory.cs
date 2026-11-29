using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TeamPulse.BuildingBlocks.Security;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Domain.Users;
using TeamPulse.Identity.Infrastructure.Persistence;

// One Postgres container for the whole assembly; each test class creates its own database.
[assembly: AssemblyFixture(typeof(PostgresContainerFixture))]

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// Hosts Identity against its own fresh database in the assembly's Postgres container (research
/// R13). It adds the private key, the database settings and a test initial-administrator password,
/// and gives tests helpers to seed data, sign in and check response shapes against the contract.
/// </summary>
/// <remarks>
/// <para>
/// <b>Log privacy (SC-007):</b> every helper records the sensitive values it touches: email
/// addresses, passwords, tokens and their signature segments, display names, team names and client
/// addresses. Tests record any others with <see cref="Sensitive"/>. When the factory is disposed it
/// fails if any captured log entry contains a recorded value, compared ordinally and ignoring case.
/// </para>
/// <para>
/// Generated values carry a random suffix (for example <c>Ana 3f9c2a</c>), and client addresses
/// come from the documentation ranges, so a match can only be a real leak.
/// </para>
/// </remarks>
public sealed class IdentityFactory : TeamPulseFactory<Program>, IAsyncLifetime
{
    #region Constants and fields

    /// <summary>The initial administrator's address, which the service creates at startup.</summary>
    public const string AdminEmail = "admin@teampulse.local";

    /// <summary>The sign-in route, relative to the host.</summary>
    public const string SignInPath = "/api/identity/sessions";

    /// <summary>The Identity OpenAPI contract, loaded once for every factory (FR-037).</summary>
    private static readonly Lazy<ContractSchema> Contract = new(() => ContractSchema.Load("identity"));

    /// <summary>The assembly's Postgres container, which holds this factory's database.</summary>
    private readonly PostgresContainerFixture _postgres;

    /// <summary>The values that must never appear in a log entry (SC-007), compared ignoring case.</summary>
    private readonly ConcurrentDictionary<string, byte> _sensitive = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Settings that replace the defaults; a null value removes the setting.</summary>
    private readonly Dictionary<string, string?> _overrides;

    /// <summary>Whether the log scan has run, so a second dispose doesn't scan again.</summary>
    private bool _scanned;

    #endregion

    #region Constructors

    /// <summary>A factory with a fresh database, as an xUnit class fixture.</summary>
    public IdentityFactory(PostgresContainerFixture postgres)
        : this(postgres, databaseName: null, overrides: null)
    {
    }

    /// <summary>
    /// A factory against <paramref name="databaseName"/>, or a fresh database when null, with
    /// <paramref name="overrides"/> applied to the settings.
    /// </summary>
    private IdentityFactory(PostgresContainerFixture postgres, string? databaseName, IReadOnlyDictionary<string, string?>? overrides)
    {
        _postgres = postgres;
        DatabaseName = databaseName;
        _overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>());
        Sensitive(AdminEmail);
        AdminPassword = Sensitive($"admin-{Suffix()}-{Suffix()}-{Suffix()}");
        DefaultClientAddress = NewClientAddress();
    }

    #endregion

    #region Properties

    /// <summary>This factory's database, created by <see cref="InitializeAsync"/> when not given.</summary>
    public string? DatabaseName { get; private set; }

    /// <summary>The configured <c>InitialAdmin__Password</c>.</summary>
    public string AdminPassword { get; }

    /// <summary>The <c>X-Forwarded-For</c> address sign-ins use unless a test gives another.</summary>
    public string DefaultClientAddress { get; }

    /// <summary>The Postgres container, so tests can create more databases or start a second factory.</summary>
    public PostgresContainerFixture Postgres => _postgres;

    #endregion

    #region Public methods

    /// <summary>
    /// A second factory against an existing database, for restart and race tests. Settings in
    /// <paramref name="overrides"/> replace the defaults; a null value removes the setting.
    /// </summary>
    public static IdentityFactory ForDatabase(
        PostgresContainerFixture postgres, string databaseName, IReadOnlyDictionary<string, string?>? overrides = null) =>
        new(postgres, databaseName, overrides);

    /// <summary>Creates this factory's database before the first test, unless one was given.</summary>
    public async ValueTask InitializeAsync()
    {
        DatabaseName ??= await _postgres.CreateDatabaseAsync("identity", TestContext.Current.CancellationToken);
    }

    /// <summary>Records <paramref name="value"/> for the log scan and returns it.</summary>
    public string Sensitive(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        _sensitive.TryAdd(value, 0);
        return value;
    }

    /// <summary>A unique, recorded email address in the reserved <c>example.test</c> domain.</summary>
    public string NewEmail(string prefix = "user") => Sensitive($"{prefix}-{Suffix()}@example.test");

    /// <summary>A unique, recorded display name.</summary>
    public string NewDisplayName(string prefix = "Ana") => Sensitive($"{prefix} {Suffix()}");

    /// <summary>A unique, recorded team name.</summary>
    public string NewTeamName(string prefix = "Team") => Sensitive($"{prefix} {Suffix()}");

    /// <summary>A unique, recorded password that meets the password rules.</summary>
    public string NewPassword() => Sensitive($"pw-{Suffix()}-{Suffix()}-{Suffix()}");

    /// <summary>A random address from the IPv6 documentation range 2001:db8::/32.</summary>
    public string NewClientAddress() =>
        Sensitive($"2001:db8:{Hex(2)}:{Hex(2)}::{Hex(2)}");

    /// <summary>A random address from the IPv4 documentation range 203.0.113.0/24.</summary>
    public string NewIPv4ClientAddress() =>
        Sensitive($"203.0.113.{RandomNumberGenerator.GetInt32(1, 255)}");

    /// <summary>Records a token and its signature segment.</summary>
    public string RecordToken(string token)
    {
        Sensitive(token);
        Sensitive(token[(token.LastIndexOf('.') + 1)..]);
        return token;
    }

    /// <summary>Inserts a team directly, with a recorded name.</summary>
    public async Task<Team> SeedTeamAsync(string? name = null)
    {
        var team = Team.Create(name is null ? NewTeamName() : Sensitive(name), DateTimeOffset.UtcNow);
        await WithDbAsync(async db =>
        {
            db.Teams.Add(team);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        return team;
    }

    /// <summary>Inserts a user directly, hashing the password like the service does.</summary>
    public async Task<SeededUser> SeedUserAsync(
        string? email = null,
        string? displayName = null,
        string? password = null,
        string role = "employee",
        Guid? teamId = null,
        Guid? managedTeamId = null,
        string status = "active")
    {
        email = email is null ? NewEmail() : Sensitive(email);
        displayName = displayName is null ? NewDisplayName() : Sensitive(displayName);
        password = password is null ? NewPassword() : Sensitive(password);
        teamId ??= (await SeedTeamAsync()).Id;
        if (role == "manager")
        {
            managedTeamId ??= teamId;
        }
        else
        {
            managedTeamId = null;
        }

        // Through the aggregate, so seeded rows satisfy the same rules as real ones.
        var now = DateTimeOffset.UtcNow;
        var hash = Services.GetRequiredService<PasswordHashing>().Hash(password);
        var user = User.Register(EmailAddress.Create(email), displayName, hash, teamId.Value, now);
        if (role != UserRole.Employee.Value)
        {
            user.ChangeRole(UserRole.Parse(role), managedTeamId, otherActiveAdministrators: 1, now);
        }

        if (status != AccountStatus.Active.Value)
        {
            user.ChangeStatus(AccountStatus.Parse(status), otherActiveAdministrators: 1, now);
        }

        await WithDbAsync(async db =>
        {
            db.Users.Add(user);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        return new SeededUser(user.Id, email, password, displayName, role, teamId.Value, managedTeamId);
    }

    /// <summary>The stored account with ID <paramref name="id"/>, or null.</summary>
    public async Task<StoredUser?> ReadUserAsync(Guid id) => StoredUser.From(await WithDbAsync(db =>
        db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, TestContext.Current.CancellationToken)));

    /// <summary>The stored account with address <paramref name="email"/>, or null.</summary>
    public async Task<StoredUser?> ReadUserByEmailAsync(string email)
    {
        var address = EmailAddress.Create(email);
        return StoredUser.From(await WithDbAsync(db =>
            db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == address, TestContext.Current.CancellationToken)));
    }

    /// <summary>Sets a status directly, bypassing the aggregate's rules.</summary>
    public Task SetStatusAsync(Guid id, string status) => WithDbAsync(db =>
        db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(
            s => s.SetProperty(u => u.Status, AccountStatus.Parse(status)), TestContext.Current.CancellationToken));

    /// <summary>Sets a role directly, bypassing the aggregate's rules.</summary>
    public Task SetRoleAsync(Guid id, string role, Guid? managedTeamId) => WithDbAsync(db =>
        db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(
            s => s.SetProperty(u => u.Role, UserRole.Parse(role)).SetProperty(u => u.ManagedTeamId, managedTeamId),
            TestContext.Current.CancellationToken));

    /// <summary>Runs <paramref name="action"/> against a database context in its own service scope.</summary>
    public async Task WithDbAsync(Func<IdentityDbContext, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
    }

    /// <summary>Runs <paramref name="action"/> against a database context in its own service scope and returns its result.</summary>
    public async Task<T> WithDbAsync<T>(Func<IdentityDbContext, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
    }

    /// <summary>A client that sends <paramref name="token"/> as a bearer token, if given.</summary>
    public HttpClient CreateClient(string? token)
    {
        var client = CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    /// <summary>Posts a sign-in from <paramref name="clientAddress"/> (or the default address).</summary>
    public async Task<HttpResponseMessage> PostSignInAsync(string email, string password, string? clientAddress = null)
    {
        using var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(SignInPath, UriKind.Relative))
        {
            Content = JsonContent.Create(new { email, password }),
        };
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", clientAddress ?? DefaultClientAddress);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Signs in, asserts success and returns the (recorded) access token.</summary>
    public async Task<string> SignInAsync(string email, string password, string? clientAddress = null)
    {
        using var response = await PostSignInAsync(email, password, clientAddress);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return RecordToken(body.GetProperty("accessToken").GetString()!);
    }

    /// <summary>Signs in as the initial administrator and returns the recorded access token.</summary>
    public Task<string> AdminTokenAsync() => SignInAsync(AdminEmail, AdminPassword);

    /// <summary>
    /// Reads the response body, checks it against the contract's schema for
    /// <paramref name="operationId"/> and the response's status, and returns it (FR-037).
    /// </summary>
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

    /// <summary>
    /// Adds the signing key, this factory's database settings and the initial-administrator password
    /// to the host's configuration, then applies the overrides.
    /// </summary>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.ConfigureWebHost(builder);
        var settings = new Dictionary<string, string?>(TestTokens.Instance.IdentitySettings)
        {
            ["Database:Host"] = _postgres.Host,
            ["Database:Port"] = _postgres.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Database:Name"] = DatabaseName ?? throw new InvalidOperationException("The database isn't created yet."),
            ["Database:Username"] = _postgres.Username,
            ["Database:Password"] = _postgres.Password,
            ["Database:SslMode"] = "Disable",
            ["InitialAdmin:Password"] = AdminPassword,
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
    }

    /// <summary>Disposes the host, then runs the SC-007 log scan once.</summary>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && !_scanned)
        {
            _scanned = true;
            AssertNoSensitiveValuesLogged();
        }
    }

    #endregion

    #region Private methods

    /// <summary>SC-007: throws when any captured log entry contains a recorded sensitive value.</summary>
    private void AssertNoSensitiveValuesLogged()
    {
        var leaks = Logs.Entries
            .SelectMany(entry => _sensitive.Keys
                .Where(value => entry.AllText.Contains(value, StringComparison.OrdinalIgnoreCase))
                .Select(value => $"[{entry.Category} {entry.EventId.Name}] contains \"{value}\": {entry.Message}"))
            .ToList();
        if (leaks.Count > 0)
        {
            throw new InvalidOperationException(
                $"SC-007: {leaks.Count} log entries contain sensitive test values:\n{string.Join('\n', leaks)}");
        }
    }

    /// <summary>A random six-character hex suffix that makes generated values unique.</summary>
    private static string Suffix() => Hex(3);

    /// <summary>The lower-case hex of <paramref name="bytes"/> random bytes.</summary>
    private static string Hex(int bytes) => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(bytes));

    #endregion
}
