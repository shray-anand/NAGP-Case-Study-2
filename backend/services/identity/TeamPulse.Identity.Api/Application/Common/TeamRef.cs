namespace TeamPulse.Identity.Application.Common;

/// <summary><c>TeamRef</c> in the contract: a team's identifier and name only.</summary>
/// <param name="Id">The team ID.</param>
/// <param name="Name">The team name.</param>
public sealed record TeamRef(Guid Id, string Name);
