using TeamPulse.Challenges.Application.Badges.Models;
using TeamPulse.Challenges.Application.Enrollments.Models;
using TeamPulse.Challenges.Domain.Leaderboards;

namespace TeamPulse.Challenges.Application.Abstractions;

/// <summary>
/// The read side of the progress store, <c>challenge-progress</c> (D23, research R5). Infrastructure
/// implements it. Member reads are keyed by the caller's <c>sub</c> only, so no caller can address
/// another member's progress or badges (FR-020). The service only reads: <c>challenge-processor</c> alone
/// writes the store.
/// </summary>
public interface IProgressQueries
{
    #region Public methods

    /// <summary>The caller's stored progress in one challenge, or null when there is none.</summary>
    /// <param name="userId">The caller's <c>sub</c>.</param>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored progress, or null.</returns>
    /// <exception cref="ProgressStoreUnavailableException">The store couldn't be read in time.</exception>
    Task<ProgressSnapshot?> GetProgressAsync(Guid userId, Guid challengeId, CancellationToken cancellationToken);

    /// <summary>Every stored team standing of one challenge, in no particular order.</summary>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The standings; empty when nobody has joined.</returns>
    /// <exception cref="ProgressStoreUnavailableException">The store couldn't be read in time.</exception>
    Task<IReadOnlyList<StandingSnapshot>> ListStandingsAsync(Guid challengeId, CancellationToken cancellationToken);

    /// <summary>Every badge the caller holds, in no particular order.</summary>
    /// <param name="userId">The caller's <c>sub</c>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The awards.</returns>
    /// <exception cref="ProgressStoreUnavailableException">The store couldn't be read in time.</exception>
    Task<IReadOnlyList<EarnedBadge>> ListBadgesAsync(Guid userId, CancellationToken cancellationToken);

    #endregion
}
