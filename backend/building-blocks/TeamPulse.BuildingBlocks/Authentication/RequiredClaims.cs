using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>A signed, current token that lacks a required claim (reason <c>missing_claim</c>).</summary>
public sealed class MissingClaimException : SecurityTokenValidationException
{
    public MissingClaimException()
    {
    }

    public MissingClaimException(string claim)
        : base($"The access token has no valid '{claim}' claim.")
    {
        Claim = claim;
    }

    public MissingClaimException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public string? Claim { get; }
}

/// <summary>
/// Checks the claims every token must carry (data-model.md section 1): <c>sub</c>, exactly one
/// known <c>role</c>, <c>team_id</c>, and <c>managed_team_id</c> for managers.
/// </summary>
internal static class RequiredClaims
{
    public static Task OnTokenValidatedAsync(TokenValidatedContext context)
    {
        var missing = context.Principal is null ? TeamPulseClaims.Subject : FindMissing(context.Principal);
        if (missing is not null)
        {
            context.Fail(new MissingClaimException(missing));
        }

        return Task.CompletedTask;
    }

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

    private static bool IsBlank(ClaimsPrincipal principal, string claim) =>
        string.IsNullOrWhiteSpace(principal.FindFirst(claim)?.Value);
}
