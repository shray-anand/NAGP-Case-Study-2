using Microsoft.Extensions.Options;
using TeamPulse.Identity.Application.Accounts;
using TeamPulse.Identity.Application.Teams;
using TeamPulse.Identity.Application.Users;

namespace TeamPulse.Identity.Application;

/// <summary>Registers Identity's use cases and their settings.</summary>
public static class ApplicationSetup
{
    #region Public methods

    /// <summary>Registers every handler (scoped, one per request) and the validated <see cref="InitialAdminOptions"/>.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services)
    {
        services.AddOptions<InitialAdminOptions>().BindConfiguration(InitialAdminOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<InitialAdminOptions>, InitialAdminOptionsValidator>();

        services.AddScoped<SignInHandler>();
        services.AddScoped<RegisterUserHandler>();
        services.AddScoped<GetOwnAccountHandler>();
        services.AddScoped<EnsureInitialAdministratorHandler>();
        services.AddScoped<ListTeamsHandler>();
        services.AddScoped<ListAdminTeamsHandler>();
        services.AddScoped<CreateTeamHandler>();
        services.AddScoped<ListUsersHandler>();
        services.AddScoped<AdministratorChange>();
        services.AddScoped<ChangeRoleHandler>();
        services.AddScoped<ChangeStatusHandler>();
        return services;
    }

    #endregion
}
