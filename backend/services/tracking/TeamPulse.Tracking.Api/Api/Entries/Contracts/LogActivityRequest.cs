namespace TeamPulse.Tracking.Api.Entries.Contracts;

/// <summary><c>LogActivityRequest</c> in the contract. Any other field, such as an activity type, is ignored (FR-017).</summary>
/// <param name="Status">Done or missed.</param>
public sealed record LogActivityRequest(string? Status);
