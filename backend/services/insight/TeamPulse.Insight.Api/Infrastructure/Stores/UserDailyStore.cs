namespace TeamPulse.Insight.Infrastructure.Stores;

/// <summary>
/// Names the member store, <c>insight-user-daily</c> (research R3), registered with
/// <c>AddTeamPulseDynamoStore</c> from the <c>UserDaily__*</c> settings (data-model.md section 13, D24).
/// </summary>
public sealed class UserDailyStore
{
    #region Constants and fields

    /// <summary>The configuration section of the store's settings.</summary>
    public const string SectionName = "UserDaily";

    /// <summary>The table when <c>UserDaily__TableName</c> isn't set.</summary>
    public const string DefaultTableName = "insight-user-daily";

    #endregion

    #region Constructors

    /// <summary>Never instantiated: the type only names the store.</summary>
    private UserDailyStore()
    {
    }

    #endregion
}
