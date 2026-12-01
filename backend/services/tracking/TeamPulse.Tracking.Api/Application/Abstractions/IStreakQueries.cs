using TeamPulse.Tracking.Application.Streaks.Models;
using TeamPulse.Tracking.Domain.Streaks;

namespace TeamPulse.Tracking.Application.Abstractions;

/// <summary>
/// The read side of the streak store, <c>tracking-streaks</c> (specs/004-event-pipeline-streaks
/// research R8). Infrastructure implements it. Every read is keyed by the caller's <c>sub</c>, so no
/// caller can address another member's streaks (FR-021). Never calls the Habit service (FR-022).
/// </summary>
public interface IStreakQueries
{
    #region Public methods

    /// <summary>One habit's stored streak in the caller's own partition, or null when there is none.</summary>
    /// <param name="userId">The caller's <c>sub</c>.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored streak, or null.</returns>
    /// <exception cref="StreakStoreUnavailableException">The store couldn't be read in time.</exception>
    Task<StreakSnapshot?> GetAsync(Guid userId, Guid habitId, CancellationToken cancellationToken);

    /// <summary>Every stored streak in the caller's own partition, in no particular order.</summary>
    /// <param name="userId">The caller's <c>sub</c>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored streaks.</returns>
    /// <exception cref="StreakStoreUnavailableException">The store couldn't be read in time.</exception>
    Task<IReadOnlyList<StoredStreak>> ListAsync(Guid userId, CancellationToken cancellationToken);

    #endregion
}
