using TeamPulse.BuildingBlocks.Security;

namespace TeamPulse.Identity.Application.Accounts;

/// <summary>The <c>Session</c> response of sign-in and registration (FR-015).</summary>
/// <param name="AccessToken">The RS256 access token.</param>
/// <param name="TokenType">Always <c>Bearer</c>.</param>
/// <param name="ExpiresAt">When the token expires; there is no renewal (FR-011).</param>
public sealed record SessionResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt)
{
    #region Public methods

    /// <summary>The response for a freshly issued token.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The session.</returns>
    public static SessionResponse From(IssuedToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return new(token.AccessToken, "Bearer", token.ExpiresAt);
    }

    #endregion
}
