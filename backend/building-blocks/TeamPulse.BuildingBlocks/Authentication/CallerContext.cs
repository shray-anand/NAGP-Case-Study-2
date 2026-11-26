using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>
/// The validated caller (data-model.md section 1). Minimal API endpoints can take it as a
/// parameter; it binds from the authenticated user.
/// </summary>
public sealed record CallerContext(string UserId, string Role, string TeamId, string? ManagedTeamId)
{
    /// <summary>Reads the caller from a validated principal.</summary>
    /// <exception cref="InvalidOperationException">The principal isn't an authenticated caller.</exception>
    public static CallerContext FromPrincipal(ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (principal.Identity?.IsAuthenticated != true)
        {
            throw new InvalidOperationException("The request has no authenticated caller.");
        }

        var role = Required(principal, TeamPulseClaims.Role);
        return new CallerContext(
            Required(principal, TeamPulseClaims.Subject),
            role,
            Required(principal, TeamPulseClaims.TeamId),
            role == Roles.Manager ? principal.FindFirst(TeamPulseClaims.ManagedTeamId)?.Value : null);
    }

    /// <summary>Minimal API binding: a <see cref="CallerContext"/> parameter reads the current user.</summary>
    public static ValueTask<CallerContext?> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.FromResult<CallerContext?>(FromPrincipal(context.User));
    }

    private static string Required(ClaimsPrincipal principal, string claim) =>
        principal.FindFirst(claim)?.Value
        ?? throw new InvalidOperationException($"The caller has no '{claim}' claim.");
}

public static class CallerContextExtensions
{
    /// <summary>The validated caller of this request.</summary>
    public static CallerContext GetCaller(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return CallerContext.FromPrincipal(context.User);
    }
}
