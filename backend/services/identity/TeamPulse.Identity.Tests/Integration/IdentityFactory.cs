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
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Identity.Data;
using TeamPulse.Identity.Security;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>A user the factory inserted directly, with the values it used.</summary>
public sealed record SeededUser(Guid Id, string Email, string Password, string DisplayName, string Role, Guid TeamId, Guid? ManagedTeamId);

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
    public const string AdminEmail = "admin@teampulse.local";
    public const string SignInPath = "/api/identity/sessions";

    private static readonly Lazy<ContractSchema> Contract = new(() => ContractSchema.Load("identity"));

    private readonly PostgresFixture _postgres;
    private readonly ConcurrentDictionary<string, byte> _sensitive = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _overrides;
    private bool _scanned;

    public IdentityFactory(PostgresFixture postgres)
        : this(postgres, databaseName: null, overrides: null)
    {
    }

    private IdentityFactory(PostgresFixture postgres, string? databaseName, IReadOnlyDictionary<string, string?>? overrides)
    {
        _postgres = postgres;
        DatabaseName = databaseName;
        _overrides = new Dictionary<string, string?>(overrides ?? new Dictionary<string, string?>());
        Sensitive(AdminEmail);
        AdminPassword = Sensitive($"admin-{Suffix()}-{Suffix()}-{Suffix()}");
        DefaultClientAddress = NewClientAddress();
    }

    /// <summary>This factory's database, created by <see cref="InitializeAsync"/> when not given.</summary>
    public string? DatabaseName { get; private set; }

    /// <summary>The configured <c>InitialAdmin__Password</c>.</summary>
    public string AdminPassword { get; }

    /// <summary>The <c>X-Forwarded-For</c> address sign-ins use unless a test gives another.</summary>
    public string DefaultClientAddress { get; }

    public PostgresFixture Postgres => _postgres;

    /// <summary>
    /// A second factory against an existing database, for restart and race tests. Settings in
    /// <paramref name="overrides"/> replace the defaults; a null value removes the setting.
    /// </summary>
    public static IdentityFactory ForDatabase(
        PostgresFixture postgres, string databaseName, IReadOnlyDictionary<string, string?>? overrides = null) =>
        new(postgres, databaseName, overrides);

    public async ValueTask InitializeAsync()
    {
        DatabaseName ??= await _postgres.CreateDatabaseAsync(TestContext.Current.CancellationToken);
    }

    // ---- Sensitive values -------------------------------------------------------------------------

    /// <summary>Records <paramref name="value"/> for the log scan and returns it.</summary>
    public string Sensitive(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        _sensitive.TryAdd(value, 0);
        return value;
    }

    public string NewEmail(string prefix = "user") => Sensitive($"{prefix}-{Suffix()}@example.test");

    public string NewDisplayName(string prefix = "Ana") => Sensitive($"{prefix} {Suffix()}");

    public string NewTeamName(string prefix = "Team") => Sensitive($"{prefix} {Suffix()}");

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

    // ---- Seeding and direct database access ---------------------------------------------------------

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

        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.CreateVersion7(),
            Email = email.Trim().ToLowerInvariant(),
            DisplayName = displayName,
            PasswordHash = Services.GetRequiredService<PasswordHashing>().Hash(password),
            Role = role,
            TeamId = teamId.Value,
            ManagedTeamId = managedTeamId,
            Status = status,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await WithDbAsync(async db =>
        {
            db.Users.Add(user);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        return new SeededUser(user.Id, email, password, displayName, role, teamId.Value, managedTeamId);
    }

    public Task<User?> ReadUserAsync(Guid id) =>
        WithDbAsync(db => db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, TestContext.Current.CancellationToken));

    public Task<User?> ReadUserByEmailAsync(string email) =>
        WithDbAsync(db => db.Users.AsNoTracking().FirstOrDefaultAsync(
            u => u.Email == email.Trim().ToLowerInvariant(), TestContext.Current.CancellationToken));

    public Task SetStatusAsync(Guid id, string status) => WithDbAsync(db =>
        db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(
            s => s.SetProperty(u => u.Status, status), TestContext.Current.CancellationToken));

    public Task SetRoleAsync(Guid id, string role, Guid? managedTeamId) => WithDbAsync(db =>
        db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(
            s => s.SetProperty(u => u.Role, role).SetProperty(u => u.ManagedTeamId, managedTeamId),
            TestContext.Current.CancellationToken));

    public async Task WithDbAsync(Func<IdentityDbContext, Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
    }

    public async Task<T> WithDbAsync<T>(Func<IdentityDbContext, Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
    }

    // ---- HTTP helpers -------------------------------------------------------------------------------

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

    // ---- Hosting --------------------------------------------------------------------------------------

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

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && !_scanned)
        {
            _scanned = true;
            AssertNoSensitiveValuesLogged();
        }
    }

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

    private static string Suffix() => Hex(3);

    private static string Hex(int bytes) => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(bytes));
}
