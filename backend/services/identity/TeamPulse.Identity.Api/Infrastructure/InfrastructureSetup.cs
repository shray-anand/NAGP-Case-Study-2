using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.Identity.Application.Abstractions;
using TeamPulse.Identity.Application.Accounts;
using TeamPulse.Identity.Application.Teams;
using TeamPulse.Identity.Application.Users;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Domain.Users;
using TeamPulse.Identity.Infrastructure.Persistence;
using TeamPulse.Identity.Infrastructure.Queries;
using TeamPulse.Identity.Infrastructure.Repositories;
using TeamPulse.Identity.Infrastructure.Security;

namespace TeamPulse.Identity.Infrastructure;

/// <summary>Registers Identity's database and the adapters behind the domain and application interfaces.</summary>
public static class InfrastructureSetup
{
    #region Public methods

    /// <summary>
    /// Registers the Postgres database with its initializer and the initial-administrator seeder,
    /// plus the repositories, unit of work, read-side queries and sign-in throttle (all scoped).
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static WebApplicationBuilder AddIdentityInfrastructure(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddTeamPulsePostgres<IdentityDbContext>();
        var services = builder.Services;
        services.AddDatabaseSeeder<IdentityDbContext, InitialAdministratorSeeder>();

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ITeamRepository, TeamRepository>();
        services.AddScoped<IIdentityUnitOfWork, IdentityUnitOfWork>();
        services.AddScoped<IAccountQueries, AccountQueries>();
        services.AddScoped<ITeamQueries, TeamQueries>();
        services.AddScoped<IUserQueries, UserQueries>();
        services.AddScoped<ISignInThrottle, SignInThrottle>();
        return builder;
    }

    #endregion
}
