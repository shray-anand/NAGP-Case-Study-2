using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Identity.Application.Common;

namespace TeamPulse.Identity.Application.Accounts;

/// <summary><c>Account</c> in the contract: the caller's own account (FR-026).</summary>
/// <param name="Id">The account ID.</param>
/// <param name="Email">The normalised email address.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Role">The current role.</param>
/// <param name="Team">The home team.</param>
/// <param name="ManagedTeam">The managed team; managers only.</param>
public sealed record Account(Guid Id, string Email, string DisplayName, string Role, TeamRef Team, TeamRef? ManagedTeam);
