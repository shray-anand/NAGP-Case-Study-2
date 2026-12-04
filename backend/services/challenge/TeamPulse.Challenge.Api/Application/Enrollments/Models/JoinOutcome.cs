namespace TeamPulse.Challenges.Application.Enrollments.Models;

/// <summary>What a join did (FR-005): a new enrollment (<c>201</c>), or the existing one unchanged (<c>200</c>).</summary>
/// <param name="Enrollment">The caller's enrollment.</param>
/// <param name="Created">True when this request joined; false when the caller had already joined.</param>
public sealed record JoinOutcome(EnrollmentModel Enrollment, bool Created);
