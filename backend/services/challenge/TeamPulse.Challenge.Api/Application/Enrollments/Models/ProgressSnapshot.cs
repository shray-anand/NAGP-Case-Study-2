namespace TeamPulse.Challenges.Application.Enrollments.Models;

/// <summary>
/// A member's stored progress in one challenge (data-model.md section 6 <c>MemberProgress.countedDays</c>
/// and <c>MemberProgress.percentComplete</c>), as <c>challenge-processor</c> wrote it.
/// </summary>
/// <param name="CountedDays">The counted days.</param>
/// <param name="PercentComplete">The counted days toward the target, capped at 100, rounded down.</param>
public sealed record ProgressSnapshot(int CountedDays, int PercentComplete);
