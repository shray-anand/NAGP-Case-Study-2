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
    public const string Employee = Roles.Employee;
    public const string Manager = Roles.Manager;
    public const string Admin = Roles.Admin;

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
}
