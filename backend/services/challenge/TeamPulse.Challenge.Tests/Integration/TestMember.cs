namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>A signed-in member for tests: the token's claims and the token itself.</summary>
/// <param name="UserId">The token's <c>sub</c>.</param>
/// <param name="TeamId">The token's <c>team_id</c>.</param>
/// <param name="Role">The token's <c>role</c>.</param>
/// <param name="ManagedTeamId">The token's <c>managed_team_id</c>, for managers.</param>
/// <param name="Token">The signed access token.</param>
public sealed record TestMember(Guid UserId, Guid TeamId, string Role, Guid? ManagedTeamId, string Token);
