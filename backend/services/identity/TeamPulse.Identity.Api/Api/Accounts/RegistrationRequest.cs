namespace TeamPulse.Identity.Api.Accounts;

/// <summary><c>RegistrationRequest</c>. Any other property, such as <c>role</c>, is ignored (FR-002).</summary>
/// <param name="Email">The email address.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Password">The password.</param>
/// <param name="TeamId">The chosen team's ID.</param>
public sealed record RegistrationRequest(string? Email, string? DisplayName, string? Password, string? TeamId);
