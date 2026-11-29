using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Identity.Application.Common;

namespace TeamPulse.Identity.Application.Users;

/// <summary><c>AdminUser</c> in the contract.</summary>
/// <param name="Id">The account ID.</param>
/// <param name="Email">The normalised email address.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Role">The role.</param>
/// <param name="Team">The home team.</param>
/// <param name="ManagedTeam">The managed team; managers only.</param>
/// <param name="Status">The account status.</param>
/// <param name="CreatedAt">When the account was created.</param>
public sealed record AdminUser(
    Guid Id, string Email, string DisplayName, string Role, TeamRef Team, TeamRef? ManagedTeam, string Status, DateTimeOffset CreatedAt);
