namespace TeamPulse.BuildingBlocks.Security;

/// <summary>A signed access token and the moment it expires.</summary>
/// <param name="AccessToken">The compact JWT.</param>
/// <param name="ExpiresAt">The token's <c>exp</c>, in whole seconds.</param>
public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAt);
