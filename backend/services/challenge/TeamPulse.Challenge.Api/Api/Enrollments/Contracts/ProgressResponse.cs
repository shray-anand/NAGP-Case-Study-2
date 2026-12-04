using TeamPulse.Challenges.Application.Enrollments.Models;

namespace TeamPulse.Challenges.Api.Enrollments.Contracts;

/// <summary><c>Progress</c> in the contract: the caller's own, with no user identifier (FR-019, FR-020).</summary>
/// <param name="ChallengeId">The challenge.</param>
/// <param name="CountedDays">The counted days.</param>
/// <param name="PercentComplete">The percent complete, 0 to 100.</param>
public sealed record ProgressResponse(Guid ChallengeId, int CountedDays, int PercentComplete)
{
    #region Public methods

    /// <summary>The response for <paramref name="progress"/>.</summary>
    /// <param name="progress">The use case's model.</param>
    /// <returns>The response.</returns>
    public static ProgressResponse From(ProgressModel progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        return new ProgressResponse(progress.ChallengeId, progress.CountedDays, progress.PercentComplete);
    }

    #endregion
}
