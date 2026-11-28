using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Infrastructure.Queries;

/// <summary>
/// A user joined with its team names, as read from the database. It uses settable properties
/// rather than a constructor, so EF Core can order and page by them in SQL. Value objects are
/// materialised by their converters and mapped to contract strings in memory, because EF Core can't
/// translate a member access on a converted value.
/// </summary>
public sealed class UserRow
{
    #region Properties

    /// <summary>The account ID.</summary>
    public Guid Id { get; init; }

    /// <summary>The email address.</summary>
    public required EmailAddress Email { get; init; }

    /// <summary>The display name.</summary>
    public required string DisplayName { get; init; }

    /// <summary>The role.</summary>
    public required UserRole Role { get; init; }

    /// <summary>The home team's ID.</summary>
    public Guid TeamId { get; init; }

    /// <summary>The home team's name.</summary>
    public required string TeamName { get; init; }

    /// <summary>The managed team's ID, if any.</summary>
    public Guid? ManagedTeamId { get; init; }

    /// <summary>The managed team's name, if any.</summary>
    public string? ManagedTeamName { get; init; }

    /// <summary>The status.</summary>
    public required AccountStatus Status { get; init; }

    /// <summary>When the account was created.</summary>
    public DateTimeOffset CreatedAt { get; init; }

    #endregion

    #region Public methods

    /// <summary>The home team as a contract reference.</summary>
    /// <returns>The reference.</returns>
    public TeamRef Team() => new(TeamId, TeamName);

    /// <summary>The managed team as a contract reference, or null.</summary>
    /// <returns>The reference, or null when the user manages no team.</returns>
    public TeamRef? ManagedTeam() => ManagedTeamId is { } id ? new TeamRef(id, ManagedTeamName!) : null;

    #endregion
}
