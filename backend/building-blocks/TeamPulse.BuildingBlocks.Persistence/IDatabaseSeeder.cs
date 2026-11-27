using Microsoft.EntityFrameworkCore;

namespace TeamPulse.BuildingBlocks.Persistence;

/// <summary>
/// Data a service needs before its first request, such as Identity's initial administrator. The
/// <see cref="DatabaseInitializer{TContext}"/> runs every registered seeder after migrating, in a
/// fresh scope, before the web server starts.
/// </summary>
/// <typeparam name="TContext">The database the seeder writes to.</typeparam>
public interface IDatabaseSeeder<TContext>
    where TContext : DbContext
{
    #region Public methods

    /// <summary>
    /// Seeds the database. Must be idempotent: it runs on every start, possibly in several tasks at
    /// the same moment.
    /// </summary>
    /// <param name="cancellationToken">Cancelled when startup is aborted.</param>
    /// <returns>A task that completes when seeding has.</returns>
    Task SeedAsync(CancellationToken cancellationToken);

    #endregion
}
