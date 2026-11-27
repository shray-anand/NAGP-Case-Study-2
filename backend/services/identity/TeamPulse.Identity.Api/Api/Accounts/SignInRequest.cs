namespace TeamPulse.Identity.Api.Accounts;

/// <summary>
/// <c>SignInRequest</c>. Fields are strings and may be missing: the field rules report them as
/// field errors rather than the framework rejecting the body.
/// </summary>
/// <param name="Email">The email address.</param>
/// <param name="Password">The password.</param>
public sealed record SignInRequest(string? Email, string? Password);
