namespace TeamPulse.Tracking.Domain.Streaks;

/// <summary>
/// One habit's streak as <c>streak-processor</c> stored it (specs/004-event-pipeline-streaks
/// data-model.md section 1 <c>Streak</c>), and the read half of the streak rules
/// (<c>backend/services/tracking/streak-rules/README.md</c>, FR-013, FR-015, FR-020). The processor
/// half lives in the Lambda; both are tested against the same <c>cases.json</c>.
/// </summary>
/// <param name="CurrentStreak">
/// The processor's current streak: the run ending on <paramref name="LatestDoneDate"/>, or 0 after a later missed day.
/// Not adjusted for time passing.
/// </param>
/// <param name="LongestStreak">The longest run in the habit's entries as they stand.</param>
/// <param name="LatestDoneDate">The habit's latest done day, or null when there is none.</param>
public sealed record StreakSnapshot(int CurrentStreak, int LongestStreak, DateOnly? LatestDoneDate)
{
    #region Properties

    /// <summary>A habit with no streak data: "no streak yet" (FR-021 answers this for anything not the caller's).</summary>
    public static StreakSnapshot Empty { get; } = new(0, 0, null);

    #endregion

    #region Public methods

    /// <summary>
    /// The current streak on the member's calendar day: the stored value while the latest done day is
    /// <paramref name="today"/> or later, or the day before; otherwise 0, because the streak has lapsed.
    /// No event announces a lapse, so only a read can apply it (research R7).
    /// </summary>
    /// <param name="today">The member's calendar day, already checked by <see cref="StreakDay"/>.</param>
    /// <returns>The current streak to show.</returns>
    public int CurrentOn(DateOnly today) =>
        LatestDoneDate is { } latest && latest >= today.AddDays(-1) ? CurrentStreak : 0;

    #endregion
}
