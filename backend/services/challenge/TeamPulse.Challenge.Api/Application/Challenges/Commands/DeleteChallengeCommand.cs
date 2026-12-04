namespace TeamPulse.Challenges.Application.Challenges.Commands;

/// <summary>Delete a challenge nobody has joined (FR-003).</summary>
/// <param name="ChallengeId">The challenge, from the route.</param>
public sealed record DeleteChallengeCommand(Guid ChallengeId);
