namespace TeamPulse.Challenges.Infrastructure.Progress;

/// <summary>
/// Names the progress store, <c>challenge-progress</c> (D23), registered with
/// <c>AddTeamPulseDynamoStore</c> from the <c>Progress__*</c> settings (data-model.md section 17, D24).
/// </summary>
public sealed class ProgressStore
{
    #region Constants and fields

    /// <summary>The configuration section of the store's settings.</summary>
    public const string SectionName = "Progress";

    /// <summary>The table when <c>Progress__TableName</c> isn't set.</summary>
    public const string DefaultTableName = "challenge-progress";

    #endregion

    #region Constructors

    /// <summary>Never instantiated: the type only names the store.</summary>
    private ProgressStore()
    {
    }

    #endregion
}
