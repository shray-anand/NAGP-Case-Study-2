namespace TeamPulse.Insight.Infrastructure.Stores;

/// <summary>
/// Names the team store, <c>insight-team-daily</c> (research R3), registered with
/// <c>AddTeamPulseDynamoStore</c> from the <c>TeamDaily__*</c> settings (data-model.md section 13, D24).
/// </summary>
public sealed class TeamDailyStore
{
    #region Constants and fields

    /// <summary>The configuration section of the store's settings.</summary>
    public const string SectionName = "TeamDaily";

    /// <summary>The table when <c>TeamDaily__TableName</c> isn't set.</summary>
    public const string DefaultTableName = "insight-team-daily";

    #endregion

    #region Constructors

    /// <summary>Never instantiated: the type only names the store.</summary>
    private TeamDailyStore()
    {
    }

    #endregion
}
