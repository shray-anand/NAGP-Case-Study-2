using TeamPulse.Challenges.Domain.Enrollments;

namespace TeamPulse.Challenges.Application.Enrollments.Models;

/// <summary>The caller's own enrollment (research R4). Carries no user identifier (FR-017, FR-020).</summary>
/// <param name="ChallengeId">The challenge joined.</param>
/// <param name="JoinedOn">The caller's calendar day when they joined.</param>
public sealed record EnrollmentModel(Guid ChallengeId, DateOnly JoinedOn)
{
    #region Public methods

    /// <summary>The model of <paramref name="enrollment"/>.</summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <returns>The model.</returns>
    public static EnrollmentModel From(Enrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        return new EnrollmentModel(enrollment.ChallengeId, enrollment.JoinedOn);
    }

    #endregion
}
