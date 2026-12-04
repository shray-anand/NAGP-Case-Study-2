namespace TeamPulse.Challenges.Application.Enrollments.Models;

/// <summary>The caller's own progress in one challenge (FR-019). Carries no user identifier (FR-020).</summary>
/// <param name="ChallengeId">The challenge.</param>
/// <param name="CountedDays">The counted days; 0 when not joined, unknown, or not processed yet.</param>
/// <param name="PercentComplete">The percent complete, 0 to 100.</param>
public sealed record ProgressModel(Guid ChallengeId, int CountedDays, int PercentComplete);
