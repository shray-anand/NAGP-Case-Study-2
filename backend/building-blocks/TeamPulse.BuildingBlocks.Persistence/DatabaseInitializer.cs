using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace TeamPulse.BuildingBlocks.Persistence;

/// <summary>
/// Prepares the database before the service accepts requests (specs/002-identity research R5).
/// Hosted services start before the web server, so this finishes first. It waits for the database,
/// applies pending migrations and runs the service's <see cref="IDatabaseSeeder{TContext}"/>s. If
/// it throws, the host fails to start and <c>RunTeamPulse</c> exits with code 1.
/// </summary>
/// <typeparam name="TContext">The service's database.</typeparam>
public sealed class DatabaseInitializer<TContext> : IHostedService
    where TContext : DbContext
{
    #region Constants and fields

    /// <summary>How long startup waits for the database before giving up.</summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(60);

    /// <summary>The longest pause between two connection attempts.</summary>
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(5);

    /// <summary>Creates the scope the context and seeders are resolved in.</summary>
    private readonly IServiceScopeFactory _scopes;

    /// <summary>Writes the startup events.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the initializer.</summary>
    /// <param name="scopes">Creates the scope the context and seeders are resolved in.</param>
    /// <param name="loggers">Creates the <see cref="PersistenceLog.Category"/> logger.</param>
    public DatabaseInitializer(IServiceScopeFactory scopes, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _scopes = scopes;
        _logger = loggers.CreateLogger(PersistenceLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Waits for the database, migrates it and seeds it.</summary>
    /// <param name="cancellationToken">Cancelled when startup is aborted.</param>
    /// <returns>A task that completes when the database is ready.</returns>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();

        await WaitForDatabaseAsync(db, cancellationToken);

        // EF Core 9 and later take a database lock while migrating, so two tasks starting together
        // don't race.
        await db.Database.MigrateAsync(cancellationToken);
        PersistenceLog.DatabaseMigrated(_logger, typeof(TContext).Name);

        foreach (var seeder in scope.ServiceProvider.GetServices<IDatabaseSeeder<TContext>>())
        {
            await seeder.SeedAsync(cancellationToken);
        }
    }

    /// <summary>Nothing to stop.</summary>
    /// <param name="cancellationToken">Unused.</param>
    /// <returns>A completed task.</returns>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    #endregion

    #region Private methods

    /// <summary>
    /// Opens a connection until one succeeds or <see cref="WaitLimit"/> has passed, backing off from
    /// 0.5 to 5 seconds. A plain connection, because EF wraps transient errors in
    /// <see cref="InvalidOperationException"/>.
    /// </summary>
    private async Task WaitForDatabaseAsync(TContext db, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var delay = TimeSpan.FromMilliseconds(500);
        while (true)
        {
            try
            {
                await using var connection = new NpgsqlConnection(db.Database.GetConnectionString());
                await connection.OpenAsync(cancellationToken);
                return;
            }
            catch (Exception e) when (e is NpgsqlException or SocketException or TimeoutException
                && Stopwatch.GetElapsedTime(started) < WaitLimit)
            {
                // Only the type: a connection error message can name the host or the user.
                PersistenceLog.DatabaseUnavailable(_logger, e.GetType().Name);
                await Task.Delay(delay, cancellationToken);
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxDelay.Ticks));
            }
        }
    }

    #endregion
}
