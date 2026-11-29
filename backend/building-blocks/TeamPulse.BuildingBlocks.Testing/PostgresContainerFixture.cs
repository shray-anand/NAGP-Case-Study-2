using Npgsql;
using Testcontainers.PostgreSql;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// One throwaway PostgreSQL container for a whole test assembly (specs/003-habits-activity-logging
/// research R15), the same image Compose uses. Register it with
/// <c>[assembly: AssemblyFixture(typeof(PostgresContainerFixture))]</c>. Each test class gets its own
/// database from <see cref="TestDatabase.CreateAsync"/>, so classes run in parallel without sharing
/// data.
/// </summary>
public sealed class PostgresContainerFixture : IAsyncLifetime
{
    #region Constants and fields

    /// <summary>The Postgres image, kept equal to the one in <c>compose.yaml</c>.</summary>
    public const string Image = "postgres:18.6-alpine3.24";

    /// <summary>The container, started by <see cref="InitializeAsync"/>.</summary>
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();

    #endregion

    #region Properties

    /// <summary>The host name the service connects to.</summary>
    public string Host => _container.Hostname;

    /// <summary>The host port mapped to the container's Postgres port.</summary>
    public int Port => _container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort);

    /// <summary>The superuser name the container was created with.</summary>
    public string Username => PostgreSqlBuilder.DefaultUsername;

    /// <summary>The superuser password the container was created with.</summary>
    public string Password => PostgreSqlBuilder.DefaultPassword;

    #endregion

    #region Public methods

    /// <summary>Starts the container once, before the assembly's first test.</summary>
    /// <returns>A task that completes when the container accepts connections.</returns>
    public async ValueTask InitializeAsync() => await _container.StartAsync();

    /// <summary>Creates an empty database, <c>&lt;prefix&gt;_&lt;guid&gt;</c>, and returns its name.</summary>
    /// <param name="prefix">A lower-case name prefix, for example <c>habit</c>.</param>
    /// <param name="cancellationToken">Cancels the statement.</param>
    /// <returns>The new database's name.</returns>
    public async Task<string> CreateDatabaseAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        var name = $"{prefix}_{Guid.NewGuid():N}";
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return name;
    }

    /// <summary>A connection string for <paramref name="database"/>, for direct checks.</summary>
    /// <param name="database">The database name.</param>
    /// <returns>The superuser connection string.</returns>
    public string ConnectionString(string database) => new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
    {
        Database = database,
    }.ConnectionString;

    /// <summary>Removes the container after the assembly's last test.</summary>
    /// <returns>A task that completes when the container is gone.</returns>
    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    #endregion
}
