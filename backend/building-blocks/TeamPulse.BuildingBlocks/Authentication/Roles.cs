namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>The three values of the <c>role</c> claim (data-model.md section 1).</summary>
public static class Roles
{
    #region Constants and fields

    /// <summary>A team member who tracks their own habits and joins challenges.</summary>
    public const string Employee = "employee";

    /// <summary>Leads one team and sees only its aggregated trends, never an individual's data.</summary>
    public const string Manager = "manager";

    /// <summary>Manages accounts, teams and roles.</summary>
    public const string Admin = "admin";

    #endregion

    #region Properties

    /// <summary>Every known role, so a token with any other value can be rejected.</summary>
    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        Employee,
        Manager,
        Admin,
    };

    #endregion
}
