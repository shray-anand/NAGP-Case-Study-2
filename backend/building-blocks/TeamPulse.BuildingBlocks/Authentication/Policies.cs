using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>
/// Authorization policies (research R3). Endpoints are protected by default: the fallback policy
/// requires an authenticated caller unless an endpoint is marked <c>AllowAnonymous</c>.
/// </summary>
public static class Policies
{
    #region Constants and fields

    /// <summary>The policy that admits callers with the <see cref="Roles.Employee"/> role.</summary>
    public const string Employee = Roles.Employee;

    /// <summary>The policy that admits callers with the <see cref="Roles.Manager"/> role.</summary>
    public const string Manager = Roles.Manager;

    /// <summary>The policy that admits callers with the <see cref="Roles.Admin"/> role.</summary>
    public const string Admin = Roles.Admin;

    #endregion

    #region Public methods

    /// <summary>Registers the authenticated-by-default fallback policy and one policy per role.</summary>
    /// <param name="services">The service collection.</param>
    internal static void AddTeamPulseAuthorization(IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser()
                .Build())
            .AddPolicy(Employee, p => p.RequireAuthenticatedUser().RequireRole(Roles.Employee))
            .AddPolicy(Manager, p => p.RequireAuthenticatedUser().RequireRole(Roles.Manager))
            .AddPolicy(Admin, p => p.RequireAuthenticatedUser().RequireRole(Roles.Admin));
    }

    #endregion
}
