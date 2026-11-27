namespace TeamPulse.Identity.Application.Accounts;

/// <summary>A registration, with its raw request fields. There is no role: it is always <c>employee</c> (FR-002).</summary>
/// <param name="Email">The email address as entered.</param>
/// <param name="DisplayName">The display name as entered.</param>
/// <param name="Password">The password as entered.</param>
/// <param name="TeamId">The chosen team's ID, as entered.</param>
public sealed record RegistrationCommand(string? Email, string? DisplayName, string? Password, string? TeamId);
