namespace TeamPulse.Identity.Application.Accounts;

/// <summary>
/// The initial administrator (data-model.md section 7 <c>InitialAdmin__*</c>, FR-028). The password
/// is generated per environment: by secrets-init locally, by Secrets Manager in AWS.
/// </summary>
public sealed class InitialAdminOptions
{
    #region Constants and fields

    /// <summary>The configuration section.</summary>
    public const string SectionName = "InitialAdmin";

    /// <summary>Not a setting: the initial administrator's display name is this constant.</summary>
    public const string DisplayName = "Administrator";

    #endregion

    #region Properties

    /// <summary>The administrator's email address.</summary>
    public string Email { get; set; } = "admin@teampulse.local";

    /// <summary>The team the administrator belongs to, created if missing.</summary>
    public string TeamName { get; set; } = "Administration";

    /// <summary>The administrator's first password. Never logged.</summary>
    public string Password { get; set; } = string.Empty;

    #endregion
}
