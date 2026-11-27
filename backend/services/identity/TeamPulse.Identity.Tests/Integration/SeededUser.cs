namespace TeamPulse.Identity.Tests.Integration;

/// <summary>A user the factory inserted directly, with the values it used.</summary>
/// <param name="Id">The account ID.</param>
/// <param name="Email">The email address as given, before normalisation.</param>
/// <param name="Password">The plain password, so tests can sign in as this user.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Role">The role value.</param>
/// <param name="TeamId">The home team.</param>
/// <param name="ManagedTeamId">The managed team, set only for a manager.</param>
public sealed record SeededUser(Guid Id, string Email, string Password, string DisplayName, string Role, Guid TeamId, Guid? ManagedTeamId);
