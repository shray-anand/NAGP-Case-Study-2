namespace TeamPulse.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Index names that code matches on, for example to classify a unique violation.</summary>
public static class IndexNames
{
    #region Constants and fields

    /// <summary>Unique: one account per email address.</summary>
    public const string UserEmail = "ix_users_email";

    /// <summary>Unique: team names ignoring case.</summary>
    public const string TeamNormalizedName = "ix_teams_normalized_name";

    #endregion
}
