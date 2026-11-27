namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>The custom claim names in TeamPulse access tokens.</summary>
public static class TeamPulseClaims
{
    #region Constants and fields

    /// <summary>The user ID claim.</summary>
    public const string Subject = "sub";

    /// <summary>The caller's role: one of <see cref="Roles.All"/>.</summary>
    public const string Role = "role";

    /// <summary>The team the caller belongs to.</summary>
    public const string TeamId = "team_id";

    /// <summary>The team a manager leads; carried by manager tokens only.</summary>
    public const string ManagedTeamId = "managed_team_id";

    #endregion
}
