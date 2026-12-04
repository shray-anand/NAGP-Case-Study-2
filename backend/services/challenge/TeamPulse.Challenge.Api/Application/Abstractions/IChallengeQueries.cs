using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Challenges.Application.Challenges.Models;

namespace TeamPulse.Challenges.Application.Abstractions;

/// <summary>The read side of the challenge list and the delete rule (research R4). Infrastructure implements it.</summary>
public interface IChallengeQueries
{
    #region Public methods

    /// <summary>
    /// One page of challenges matching <paramref name="filter"/>: active first, then upcoming, then
    /// ended on the caller's <c>today</c>; within each by start date, then ID.
    /// </summary>
    /// <param name="filter">The validated filters and the caller's day.</param>
    /// <param name="callerId">The caller's <c>sub</c>, for <c>joined</c> and the joined filter.</param>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page.</returns>
    Task<PagedResponse<ChallengeModel>> ListAsync(ChallengeListFilter filter, Guid callerId, PageRequest page, CancellationToken cancellationToken);

    /// <summary>One challenge with the caller's <c>joined</c>, or null when there is none.</summary>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="callerId">The caller's <c>sub</c>.</param>
    /// <param name="today">The caller's calendar day.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The challenge, or null.</returns>
    Task<ChallengeModel?> GetAsync(Guid challengeId, Guid callerId, DateOnly today, CancellationToken cancellationToken);

    /// <summary>Whether anybody has joined the challenge (FR-003).</summary>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>True when at least one enrollment exists.</returns>
    Task<bool> HasParticipantsAsync(Guid challengeId, CancellationToken cancellationToken);

    #endregion
}
