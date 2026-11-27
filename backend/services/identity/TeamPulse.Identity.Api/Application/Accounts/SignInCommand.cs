namespace TeamPulse.Identity.Application.Accounts;

/// <summary>A sign-in attempt, with its raw request fields.</summary>
/// <param name="Email">The email address as entered.</param>
/// <param name="Password">The password as entered.</param>
/// <param name="ClientAddress">The caller's address, resolved behind the trusted proxies.</param>
public sealed record SignInCommand(string? Email, string? Password, string ClientAddress);
