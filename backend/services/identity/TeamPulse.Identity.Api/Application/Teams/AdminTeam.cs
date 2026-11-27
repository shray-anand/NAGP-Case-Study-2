namespace TeamPulse.Identity.Application.Teams;

/// <summary><c>AdminTeam</c> in the contract.</summary>
/// <param name="Id">The team ID.</param>
/// <param name="Name">The team name.</param>
/// <param name="MemberCount">Active accounts whose home team this is.</param>
/// <param name="CreatedAt">When the team was created.</param>
public sealed record AdminTeam(Guid Id, string Name, int MemberCount, DateTimeOffset CreatedAt);
