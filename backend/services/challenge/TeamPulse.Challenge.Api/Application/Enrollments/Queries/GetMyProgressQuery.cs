namespace TeamPulse.Challenges.Application.Enrollments.Queries;

/// <summary>Read the caller's own progress in one challenge.</summary>
/// <param name="ChallengeId">The challenge, from the route.</param>
public sealed record GetMyProgressQuery(Guid ChallengeId);
