namespace TeamPulse.Insight.Application.Validation;

/// <summary>
/// A validated analytics request (data-model.md section 10): the caller's day, a range of 1 to 90 days
/// within the last 365 days and ending no later than <paramref name="Today"/>, and an optional type.
/// </summary>
/// <param name="Today">The caller's calendar day.</param>
/// <param name="From">The first day, inclusive.</param>
/// <param name="To">The last day, inclusive.</param>
/// <param name="ActivityType">The activity type filter, or null for all types.</param>
public sealed record AnalyticsRange(DateOnly Today, DateOnly From, DateOnly To, string? ActivityType)
{
    #region Properties

    /// <summary>Every date from <see cref="From"/> to <see cref="To"/>, in order.</summary>
    public IReadOnlyList<DateOnly> Dates =>
        Enumerable.Range(0, To.DayNumber - From.DayNumber + 1).Select(From.AddDays).ToList();

    /// <summary>The selected activity types, in canonical order.</summary>
    public IReadOnlyList<string> SelectedTypes => ActivityTypes.Selected(ActivityType);

    #endregion
}
