namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>The three values of the <c>role</c> claim (data-model.md section 1).</summary>
public static class Roles
{
    public const string Employee = "employee";
    public const string Manager = "manager";
    public const string Admin = "admin";

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        Employee,
        Manager,
        Admin,
    };
}

/// <summary>The custom claim names in TeamPulse access tokens.</summary>
public static class TeamPulseClaims
{
    public const string Subject = "sub";
    public const string Role = "role";
    public const string TeamId = "team_id";
    public const string ManagedTeamId = "managed_team_id";
}
