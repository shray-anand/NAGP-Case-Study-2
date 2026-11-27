using Npgsql;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>The migrated schema and its database-level rules (data-model.md sections 1 to 3).</summary>
public sealed class SchemaTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    #region Tests

    /// <summary>The startup migration creates exactly the users, teams and sign-in throttle tables.</summary>
    [Fact]
    public async Task The_migration_creates_the_three_tables()
    {
        _ = factory.Services; // starts the service, which migrates

        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_name <> '__EFMigrationsHistory' ORDER BY 1",
            connection);
        var tables = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                tables.Add(reader.GetString(0));
            }
        }

        Assert.Equal(["sign_in_throttles", "teams", "users"], tables);
    }

    /// <summary>FR-020: the <c>ck_users_managed_team</c> check refuses a manager row with no managed team.</summary>
    [Fact]
    public async Task A_manager_without_a_managed_team_is_rejected_by_the_database()
    {
        var team = await factory.SeedTeamAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertUserAsync("manager", team.Id, managedTeamId: null));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal("ck_users_managed_team", error.ConstraintName);
    }

    /// <summary>FR-020: the <c>ck_users_managed_team</c> check refuses a managed team on any role but manager.</summary>
    [Fact]
    public async Task An_employee_with_a_managed_team_is_rejected_by_the_database()
    {
        var team = await factory.SeedTeamAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => InsertUserAsync("employee", team.Id, managedTeamId: team.Id));

        Assert.Equal("ck_users_managed_team", error.ConstraintName);
    }

    /// <summary>The <c>ck_users_role</c> and <c>ck_users_status</c> checks refuse values outside the known sets.</summary>
    [Fact]
    public async Task An_unknown_role_or_status_is_rejected_by_the_database()
    {
        var team = await factory.SeedTeamAsync();

        var role = await Assert.ThrowsAsync<PostgresException>(() => InsertUserAsync("boss", team.Id, null));
        var status = await Assert.ThrowsAsync<PostgresException>(() => InsertUserAsync("employee", team.Id, null, status: "paused"));

        Assert.Equal("ck_users_role", role.ConstraintName);
        Assert.Equal("ck_users_status", status.ConstraintName);
    }

    /// <summary>FR-016: the unique index on the normalised name refuses a second team whose name differs only in case.</summary>
    [Fact]
    public async Task A_second_team_with_the_same_normalized_name_is_rejected()
    {
        var first = await factory.SeedTeamAsync();

        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "INSERT INTO teams (id, name, normalized_name, created_at) VALUES ($1, $2, $3, now())", connection);
        command.Parameters.AddWithValue(Guid.CreateVersion7());
        command.Parameters.AddWithValue(first.Name.ToUpperInvariant());
        command.Parameters.AddWithValue(first.NormalizedName);
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("ix_teams_normalized_name", error.ConstraintName);
    }

    #endregion

    #region Private methods

    /// <summary>Inserts a user row with raw SQL, bypassing the aggregate, so only the database's own rules apply.</summary>
    private async Task InsertUserAsync(string role, Guid teamId, Guid? managedTeamId, string status = "active")
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO users (id, email, display_name, password_hash, role, team_id, managed_team_id, status, created_at, updated_at)
            VALUES ($1, $2, $3, 'x', $4, $5, $6, $7, now(), now())
            """,
            connection);
        command.Parameters.AddWithValue(Guid.CreateVersion7());
        command.Parameters.AddWithValue(factory.NewEmail());
        command.Parameters.AddWithValue(factory.NewDisplayName());
        command.Parameters.AddWithValue(role);
        command.Parameters.AddWithValue(teamId);
        command.Parameters.AddWithValue(managedTeamId is null ? DBNull.Value : managedTeamId.Value);
        command.Parameters.AddWithValue(status);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>An open connection to the factory's database, after starting the service so it is migrated.</summary>
    private async Task<NpgsqlConnection> OpenAsync()
    {
        _ = factory.Services;
        var connection = new NpgsqlConnection(factory.Postgres.ConnectionString(factory.DatabaseName!));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    #endregion
}
