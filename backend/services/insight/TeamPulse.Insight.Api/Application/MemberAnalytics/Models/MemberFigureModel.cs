namespace TeamPulse.Insight.Application.MemberAnalytics.Models;

/// <summary>
/// A member's figure over some days and types (data-model.md section 9 <c>MemberFigure</c>).
/// </summary>
/// <param name="Done">Entries marked done.</param>
/// <param name="Missed">Entries marked missed.</param>
/// <param name="CompletionRate">The completion rate, or null with no entries.</param>
/// <param name="Completed">Habits marked completed.</param>
public sealed record MemberFigureModel(int Done, int Missed, int? CompletionRate, int Completed)
{
    #region Public methods

    /// <summary>The figure of the summed records, with its own completion rate.</summary>
    /// <param name="records">The member days the figure covers.</param>
    /// <returns>The figure; all zeros and a null rate when there are none.</returns>
    public static MemberFigureModel Sum(IEnumerable<MemberDayRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        int done = 0, missed = 0, completed = 0;
        foreach (var record in records)
        {
            done += record.Done;
            missed += record.Missed;
            completed += record.Completed;
        }

        return new MemberFigureModel(done, missed, MemberAnalytics.CompletionRate.Of(done, missed), completed);
    }

    #endregion
}
