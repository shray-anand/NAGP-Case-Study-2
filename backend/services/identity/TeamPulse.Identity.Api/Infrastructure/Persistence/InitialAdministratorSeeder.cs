using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.Identity.Application.Accounts;

namespace TeamPulse.Identity.Infrastructure.Persistence;

/// <summary>Runs <see cref="EnsureInitialAdministratorHandler"/> after the migrations, at every start.</summary>
public sealed class InitialAdministratorSeeder : IDatabaseSeeder<IdentityDbContext>
{
    #region Constants and fields

    /// <summary>The use case that creates the administrator once.</summary>
    private readonly EnsureInitialAdministratorHandler _handler;

    #endregion

    #region Constructors

    /// <summary>Creates the seeder.</summary>
    /// <param name="handler">The use case that creates the administrator once.</param>
    public InitialAdministratorSeeder(EnsureInitialAdministratorHandler handler)
    {
        _handler = handler;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task SeedAsync(CancellationToken cancellationToken) => _handler.HandleAsync(cancellationToken);

    #endregion
}
