using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>
/// The validated caller (data-model.md section 1). Minimal API endpoints can take it as a
/// parameter; it binds from the <see cref="ICallerFeature"/> that
/// <see cref="TeamPulseAuthMiddleware"/> set, or from the authenticated user.
/// </summary>
/// <param name="UserId">The <c>sub</c> claim.</param>
/// <param name="Role">The <c>role</c> claim.</param>
/// <param name="TeamId">The <c>team_id</c> claim.</param>
/// <param name="ManagedTeamId">The <c>managed_team_id</c> claim; managers only.</param>
public sealed record CallerContext(string UserId, string Role, string TeamId, string? ManagedTeamId)
{
    #region Public methods

    /// <summary>Reads the caller from a validated principal.</summary>
    /// <param name="principal">The authenticated user.</param>
    /// <returns>The caller.</returns>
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

    /// <summary>The caller of <paramref name="context"/>: the resolved feature, else the principal.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The caller.</returns>
    /// <exception cref="InvalidOperationException">The request has no authenticated caller.</exception>
    public static CallerContext FromHttpContext(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Features.Get<ICallerFeature>()?.Caller ?? FromPrincipal(context.User);
    }

    /// <summary>Minimal API binding: a <see cref="CallerContext"/> parameter reads the current caller.</summary>
    /// <param name="context">The request.</param>
    /// <param name="parameter">The endpoint parameter, unused.</param>
    /// <returns>The caller.</returns>
    public static ValueTask<CallerContext?> BindAsync(HttpContext context, ParameterInfo parameter) =>
        ValueTask.FromResult<CallerContext?>(FromHttpContext(context));

    #endregion

    #region Private methods

    /// <summary>The value of a claim the token must carry.</summary>
    private static string Required(ClaimsPrincipal principal, string claim) =>
        principal.FindFirst(claim)?.Value
        ?? throw new InvalidOperationException($"The caller has no '{claim}' claim.");

    #endregion
}
