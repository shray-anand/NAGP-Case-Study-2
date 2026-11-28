using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>The initial administrator (FR-028, FR-030, research R5).</summary>
public sealed class InitialAdminTests(PostgresContainerFixture postgres)
{
    #region Tests

    /// <summary>
    /// FR-028: the first start creates the Administration team and one active administrator in it,
    /// and logs <c>initial_admin_created</c> with their IDs.
    /// </summary>
    [Fact]
    public async Task The_first_start_creates_the_initial_team_and_one_active_administrator()
    {
        await using var factory = new IdentityFactory(postgres);
        await factory.InitializeAsync();

        var admin = await factory.ReadUserByEmailAsync(IdentityFactory.AdminEmail);

        Assert.NotNull(admin);
        Assert.Equal("admin", admin.Role);
        Assert.Equal("active", admin.Status);
        Assert.Equal("Administrator", admin.DisplayName);
        Assert.Null(admin.ManagedTeamId);
        var team = await factory.WithDbAsync(db => db.Teams.SingleAsync(t => t.Id == admin.TeamId, TestContext.Current.CancellationToken));
        Assert.Equal("Administration", team.Name);
        Assert.Equal(1, await CountAdminsAsync(factory));

        var created = Assert.Single(factory.Logs.WithEvent("initial_admin_created"));
        Assert.Equal(admin.Id, created["userId"]);
        Assert.Equal(team.Id, created["teamId"]);
    }

    /// <summary>
    /// FR-030: a restart with a different configured password keeps the original hash, creates no
    /// second administrator, and the original password still signs in.
    /// </summary>
    [Fact]
    public async Task A_restart_with_another_password_changes_nothing()
    {
        string database;
        string originalPassword;
        string originalHash;
        await using (var first = new IdentityFactory(postgres))
        {
            await first.InitializeAsync();
            database = first.DatabaseName!;
            originalPassword = first.AdminPassword;
            originalHash = (await first.ReadUserByEmailAsync(IdentityFactory.AdminEmail))!.PasswordHash;
        }

        await using var second = IdentityFactory.ForDatabase(
            postgres, database, new Dictionary<string, string?> { ["InitialAdmin:Password"] = "another-password-1234" });
        second.Sensitive("another-password-1234");
        second.Sensitive(originalPassword);

        var admin = await second.ReadUserByEmailAsync(IdentityFactory.AdminEmail);

        Assert.Equal(originalHash, admin!.PasswordHash);
        Assert.Empty(second.Logs.WithEvent("initial_admin_created"));
        Assert.Equal(1, await CountAdminsAsync(second));
        await second.SignInAsync(IdentityFactory.AdminEmail, originalPassword);
    }

    /// <summary>FR-030: when an account already has the configured address, startup neither promotes it nor creates another administrator.</summary>
    [Fact]
    public async Task An_existing_user_with_the_configured_email_is_left_untouched()
    {
        string database;
        string existingEmail;
        Guid existingId;
        await using (var first = new IdentityFactory(postgres))
        {
            await first.InitializeAsync();
            database = first.DatabaseName!;
            var existing = await first.SeedUserAsync(role: "employee");
            existingEmail = existing.Email;
            existingId = existing.Id;
        }

        await using var second = IdentityFactory.ForDatabase(
            postgres, database, new Dictionary<string, string?> { ["InitialAdmin:Email"] = existingEmail });
        second.Sensitive(existingEmail);

        var user = await second.ReadUserAsync(existingId);

        Assert.Equal("employee", user!.Role);
        Assert.Empty(second.Logs.WithEvent("initial_admin_created"));
        Assert.Equal(1, await CountAdminsAsync(second));
    }

    /// <summary>FR-030, research R5: two instances racing on one empty database create exactly one administrator between them.</summary>
    [Fact]
    public async Task Two_instances_starting_against_one_empty_database_create_exactly_one_administrator()
    {
        var database = await postgres.CreateDatabaseAsync("identity", TestContext.Current.CancellationToken);
        var settings = new Dictionary<string, string?> { ["InitialAdmin:Password"] = "shared-initial-password-5678" };
        await using var a = IdentityFactory.ForDatabase(postgres, database, settings);
        await using var b = IdentityFactory.ForDatabase(postgres, database, settings);
        a.Sensitive("shared-initial-password-5678");
        b.Sensitive("shared-initial-password-5678");

        await Task.WhenAll(Task.Run(() => a.Services), Task.Run(() => b.Services));

        Assert.Equal(1, await CountAdminsAsync(a));
        Assert.Single(a.Logs.WithEvent("initial_admin_created").Concat(b.Logs.WithEvent("initial_admin_created")));
    }

    /// <summary>
    /// FR-004, FR-028: a missing or under-12-character initial password stops startup with a log
    /// entry that names <c>InitialAdmin__Password</c> but never contains the value.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("eleven-char")]
    public async Task A_missing_or_too_short_initial_password_fails_startup_naming_the_setting(string? password)
    {
        var database = await postgres.CreateDatabaseAsync("identity", TestContext.Current.CancellationToken);
        await using var factory = IdentityFactory.ForDatabase(
            postgres, database, new Dictionary<string, string?> { ["InitialAdmin:Password"] = password });

        Assert.ThrowsAny<Exception>(() => factory.Services);

        var logged = string.Join('\n', factory.Logs.Entries.Select(e => e.AllText));
        Assert.Contains("InitialAdmin__Password", logged, StringComparison.Ordinal);
        if (password is not null)
        {
            Assert.DoesNotContain(password, logged, StringComparison.Ordinal);
        }
    }

    #endregion

    #region Private methods

    /// <summary>The number of administrator accounts, whatever their status, in <paramref name="factory"/>'s database.</summary>
    private static Task<int> CountAdminsAsync(IdentityFactory factory) =>
        factory.WithDbAsync(db => db.Users.CountAsync(u => u.Role == UserRole.Admin, TestContext.Current.CancellationToken));

    #endregion
}
