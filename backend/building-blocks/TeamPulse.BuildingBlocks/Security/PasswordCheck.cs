namespace TeamPulse.BuildingBlocks.Security;

/// <summary>The outcome of checking a password against a stored hash.</summary>
public enum PasswordCheck
{
    /// <summary>The password doesn't match the hash.</summary>
    Failed,

    /// <summary>The password matches the hash.</summary>
    Succeeded,

    /// <summary>Correct, but the stored hash uses fewer iterations than now configured.</summary>
    SucceededRehashNeeded,
}
