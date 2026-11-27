namespace TeamPulse.Identity.Accounts;

/// <summary><c>TeamRef</c> in the contract: a team's identifier and name only.</summary>
public sealed record TeamRef(Guid Id, string Name);

/// <summary><c>Account</c> in the contract: the caller's own account (FR-026).</summary>
public sealed record Account(Guid Id, string Email, string DisplayName, string Role, TeamRef Team, TeamRef? ManagedTeam);

/// <summary>
/// <c>SignInRequest</c>. Fields are strings and may be missing: the field rules report them as
/// field errors rather than the framework rejecting the body.
/// </summary>
public sealed record SignInRequest(string? Email, string? Password);

/// <summary><c>RegistrationRequest</c>. Any other property, such as <c>role</c>, is ignored (FR-002).</summary>
public sealed record RegistrationRequest(string? Email, string? DisplayName, string? Password, string? TeamId);
