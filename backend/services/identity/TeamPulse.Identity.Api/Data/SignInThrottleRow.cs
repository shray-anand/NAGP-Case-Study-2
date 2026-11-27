namespace TeamPulse.Identity.Data;

/// <summary>
/// Failed sign-ins for one email address from one client address (data-model.md section 3, table
/// <c>sign_in_throttles</c>). Neither address is stored: the key is a hash of both.
/// </summary>
public sealed class SignInThrottleRow
{
    /// <summary>Lowercase hex SHA-256 of <c>normalizedEmail + "|" + clientAddress</c>.</summary>
    public string ThrottleKey { get; set; } = string.Empty;

    public int FailureCount { get; set; }

    public DateTimeOffset WindowStartedAt { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }
}
