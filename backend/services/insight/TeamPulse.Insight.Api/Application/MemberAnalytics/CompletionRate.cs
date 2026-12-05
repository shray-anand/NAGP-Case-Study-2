namespace TeamPulse.Insight.Application.MemberAnalytics;

/// <summary>
/// The completion rate of the analytics rules (data-model.md section 6 <c>AnalyticsRules</c>,
/// backend/services/insight/analytics-rules/README.md): done entries as a percentage of done and missed
/// entries, rounded to the nearest whole percent with halves up, in integers. Every figure computes its
/// rate from its own counts, never as an average of rounded rates.
/// </summary>
public static class CompletionRate
{
    #region Public methods

    /// <summary><c>floor((200 × done + total) / (2 × total))</c>, or null when there are no entries.</summary>
    /// <param name="done">Entries marked done, at least 0.</param>
    /// <param name="missed">Entries marked missed, at least 0.</param>
    /// <returns>The rate from 0 to 100, or null when <c>done + missed = 0</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A count is negative.</exception>
    public static int? Of(long done, long missed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(done);
        ArgumentOutOfRangeException.ThrowIfNegative(missed);
        var total = done + missed;
        return total == 0 ? null : (int)(((200 * done) + total) / (2 * total));
    }

    #endregion
}
