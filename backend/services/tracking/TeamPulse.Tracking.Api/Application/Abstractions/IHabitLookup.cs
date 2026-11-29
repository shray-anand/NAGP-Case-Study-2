namespace TeamPulse.Tracking.Application.Abstractions;

/// <summary>
/// Asks the Habit service about one habit with the caller's own token (system design section 4.2,
/// research R10, FR-035). Habit applies its own access rule, so authorization stays in one place.
/// </summary>
public interface IHabitLookup
{
    #region Public methods

    /// <summary>Reads the habit as the current caller sees it.</summary>
    /// <param name="habitId">The habit.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The outcome; never throws for an unreachable or failing Habit.</returns>
    Task<HabitLookupResult> FindAsync(Guid habitId, CancellationToken cancellationToken);

    #endregion
}
