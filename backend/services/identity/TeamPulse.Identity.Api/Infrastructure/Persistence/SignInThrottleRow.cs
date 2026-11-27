namespace TeamPulse.Identity.Infrastructure.Persistence;

/// <summary>
/// Failed sign-ins for one email address from one client address (data-model.md section 3, table
/// <c>sign_in_throttles</c>). A security mechanism, not part of the domain. Neither address is
/// stored: the key is a hash of both.
/// </summary>
public sealed class SignInThrottleRow
{
    #region Properties

    /// <summary>Lowercase hex SHA-256 of <c>normalizedEmail + "|" + clientAddress</c>.</summary>
    public string ThrottleKey { get; set; } = string.Empty;

    /// <summary>Failures in the current window.</summary>
    public int FailureCount { get; set; }

    /// <summary>When the current 15-minute window started.</summary>
    public DateTimeOffset WindowStartedAt { get; set; }

    /// <summary>The end of the lock, if the pair is locked.</summary>
    public DateTimeOffset? LockedUntil { get; set; }

    #endregion
}
