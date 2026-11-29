using Npgsql;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>Startup waits for the database (research R5).</summary>
public sealed class DatabaseStartupTests(PostgresContainerFixture postgres)
{
    #region Tests

    /// <summary>
    /// Research R5: startup retries until a missing database appears, logs that it is waiting
    /// without the password, and then creates the initial administrator.
    /// </summary>
    [Fact]
    public async Task Startup_waits_for_a_database_that_is_not_there_yet()
    {
        // The database is created only after the service has started waiting for it.
        var name = $"identity_{Guid.NewGuid():N}";
        await using var factory = IdentityFactory.ForDatabase(postgres, name);

        var starting = Task.Run(() => factory.Services, TestContext.Current.CancellationToken);

        // Wait until the service reports that it is waiting, rather than for a fixed time: a cold
        // host can take longer than a few seconds to reach its first connection attempt.
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (factory.Logs.WithEvent("DatabaseUnavailable").Count == 0 && !starting.IsCompleted && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.False(starting.IsCompleted, "startup finished before the database existed");

        await using (var connection = new NpgsqlConnection(postgres.ConnectionString("postgres")))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await starting.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        Assert.NotEmpty(factory.Logs.WithEvent("DatabaseUnavailable"));
        Assert.NotNull(await factory.ReadUserByEmailAsync(IdentityFactory.AdminEmail));
        Assert.All(factory.Logs.WithEvent("DatabaseUnavailable"), e => Assert.DoesNotContain("Password", e.AllText, StringComparison.OrdinalIgnoreCase));
    }

    #endregion
}
