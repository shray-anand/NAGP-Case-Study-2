using Npgsql;
using Testcontainers.PostgreSql;
using TeamPulse.Identity.Tests.Integration;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// One throwaway PostgreSQL container for the whole test assembly (research R13), the same image
/// Compose uses. Each test class gets its own database from <see cref="CreateDatabaseAsync"/>, so
/// classes can run in parallel without sharing data.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Image = "postgres:18.6-alpine3.24";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();

    public string Host => _container.Hostname;

    public int Port => _container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort);

    public string Username => PostgreSqlBuilder.DefaultUsername;

    public string Password => PostgreSqlBuilder.DefaultPassword;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    /// <summary>Creates an empty database, <c>identity_&lt;guid&gt;</c>, and returns its name.</summary>
    public async Task<string> CreateDatabaseAsync(CancellationToken cancellationToken = default)
    {
        var name = $"identity_{Guid.NewGuid():N}";
        await using var connection = new NpgsqlConnection(_container.GetConnectionString());
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return name;
    }

    /// <summary>A connection string for <paramref name="database"/>, for direct checks.</summary>
    public string ConnectionString(string database) => new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
    {
        Database = database,
    }.ConnectionString;

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
