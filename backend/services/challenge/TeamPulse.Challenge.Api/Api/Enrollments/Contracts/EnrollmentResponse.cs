using TeamPulse.Challenges.Application.Enrollments.Models;

namespace TeamPulse.Challenges.Api.Enrollments.Contracts;

/// <summary><c>Enrollment</c> in the contract: the caller's own, with no user identifier (FR-017, FR-020).</summary>
/// <param name="ChallengeId">The challenge joined.</param>
/// <param name="JoinedOn">The caller's calendar day when they joined.</param>
public sealed record EnrollmentResponse(Guid ChallengeId, DateOnly JoinedOn)
{
    #region Public methods

    /// <summary>The response for <paramref name="enrollment"/>.</summary>
    /// <param name="enrollment">The use case's model.</param>
    /// <returns>The response.</returns>
    public static EnrollmentResponse From(EnrollmentModel enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        return new EnrollmentResponse(enrollment.ChallengeId, enrollment.JoinedOn);
    }

    #endregion
}
