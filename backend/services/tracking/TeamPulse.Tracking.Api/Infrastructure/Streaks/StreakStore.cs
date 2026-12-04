namespace TeamPulse.Tracking.Infrastructure.Streaks;

/// <summary>
/// Names the streak store, <c>tracking-streaks</c>, registered with <c>AddTeamPulseDynamoStore</c> from
/// the <c>Streaks__*</c> settings (specs/004-event-pipeline-streaks research R8, R9; D24).
/// </summary>
public sealed class StreakStore
{
    #region Constants and fields

    /// <summary>The configuration section of the store's settings.</summary>
    public const string SectionName = "Streaks";

    /// <summary>The table when <c>Streaks__TableName</c> isn't set.</summary>
    public const string DefaultTableName = "tracking-streaks";

    #endregion

    #region Constructors

    /// <summary>Never instantiated: the type only names the store.</summary>
    private StreakStore()
    {
    }

    #endregion
}
