namespace TeamPulse.Identity.Api.Admin;

/// <summary><c>SetRoleRequest</c>.</summary>
/// <param name="Role">The new role.</param>
/// <param name="ManagedTeamId">Required for managers and ignored otherwise.</param>
public sealed record SetRoleRequest(string? Role, string? ManagedTeamId);
