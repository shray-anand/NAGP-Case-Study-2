namespace TeamPulse.Challenges.Domain.Leaderboards;

/// <summary>
/// Whether a leaderboard can still change (FR-018, data-model.md section 12 <c>Leaderboard.results</c>,
/// research R3): before the start, while the challenge runs, after it ends while late days can still be
/// logged, and from the day nothing can change any more.
/// </summary>
public sealed record LeaderboardResults
{
    #region Constants and fields

    /// <summary>Before the start date.</summary>
    public static readonly LeaderboardResults NotStarted = new("notStarted");

    /// <summary>From the start date to the end date.</summary>
    public static readonly LeaderboardResults Live = new("live");

    /// <summary>From the day after the end to <c>endDate + 9</c>: late days can still be logged.</summary>
    public static readonly LeaderboardResults Provisional = new("provisional");

    /// <summary>From <c>endDate + 10</c> on.</summary>
    public static readonly LeaderboardResults Final = new("final");

    #endregion

    #region Constructors

    /// <summary>Creates one of the fixed values.</summary>
    private LeaderboardResults(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>The serialised value, for example <c>provisional</c>.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The value.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString() => Value;

    #endregion
}
