namespace TeamPulse.Notification.Store;

/// <summary>The answer to one claim attempt.</summary>
/// <param name="Status">What the attempt found.</param>
/// <param name="Token">The claim token, only when <see cref="ClaimStatus.Claimed"/>.</param>
public sealed record ClaimAttempt(ClaimStatus Status, string? Token);
