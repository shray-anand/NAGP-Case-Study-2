namespace TeamPulse.Identity.Data;

/// <summary>
/// A user account (data-model.md section 2, table <c>users</c>). <see cref="ManagedTeamId"/> is set
/// exactly when <see cref="Role"/> is <c>manager</c>; the database enforces that too.
/// </summary>
public sealed class User
{
    public Guid Id { get; set; }

    /// <summary>The normalised address: trimmed and lower-cased. Unique.</summary>
    public string Email { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>PasswordHasher v3 output. Never returned or logged.</summary>
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary><c>employee</c>, <c>manager</c> or <c>admin</c>.</summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>Set at registration and never changed (FR-025).</summary>
    public Guid TeamId { get; set; }

    public Team? Team { get; set; }

    public Guid? ManagedTeamId { get; set; }

    public Team? ManagedTeam { get; set; }

    /// <summary><c>active</c> or <c>deactivated</c>.</summary>
    public string Status { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
