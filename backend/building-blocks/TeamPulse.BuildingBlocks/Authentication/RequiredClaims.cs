using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>
/// Checks the claims every token must carry (data-model.md section 1): <c>sub</c>, exactly one
/// known <c>role</c>, <c>team_id</c>, and <c>managed_team_id</c> for managers.
/// </summary>
internal static class RequiredClaims
{
    #region Public methods

    /// <summary>
    /// The JwtBearer <c>OnTokenValidated</c> handler: fails the request with a
    /// <see cref="MissingClaimException"/> when a required claim is missing.
    /// </summary>
    /// <param name="context">The context of the token that passed signature and lifetime checks.</param>
    /// <returns>A completed task.</returns>
    public static Task OnTokenValidatedAsync(TokenValidatedContext context)
    {
        var missing = context.Principal is null ? TeamPulseClaims.Subject : FindMissing(context.Principal);
        if (missing is not null)
        {
            context.Fail(new MissingClaimException(missing));
        }

        return Task.CompletedTask;
    }

    /// <summary>The first required claim that is missing or invalid, checked in a fixed order.</summary>
    /// <param name="principal">The validated principal.</param>
    /// <returns>The claim's name, or null when every required claim is present.</returns>
    internal static string? FindMissing(ClaimsPrincipal principal)
    {
        if (IsBlank(principal, TeamPulseClaims.Subject))
        {
            return TeamPulseClaims.Subject;
        }

        var roles = principal.FindAll(TeamPulseClaims.Role).ToList();
        if (roles.Count != 1 || !Roles.All.Contains(roles[0].Value))
        {
            return TeamPulseClaims.Role;
        }

        if (IsBlank(principal, TeamPulseClaims.TeamId))
        {
            return TeamPulseClaims.TeamId;
        }

        if (roles[0].Value == Roles.Manager && IsBlank(principal, TeamPulseClaims.ManagedTeamId))
        {
            return TeamPulseClaims.ManagedTeamId;
        }

        return null;
    }

    #endregion

    #region Private methods

    /// <summary>Whether the claim is absent or holds only whitespace.</summary>
    private static bool IsBlank(ClaimsPrincipal principal, string claim) =>
        string.IsNullOrWhiteSpace(principal.FindFirst(claim)?.Value);

    #endregion
}
