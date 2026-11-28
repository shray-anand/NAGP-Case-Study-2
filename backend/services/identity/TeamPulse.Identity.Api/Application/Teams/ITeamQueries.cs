using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Application.Common;

namespace TeamPulse.Identity.Application.Teams;

/// <summary>Read-side queries for teams, ordered by name (byte order of the normalised name), then ID.</summary>
public interface ITeamQueries
{
    #region Public methods

    /// <summary>Team identifiers and names only, for the public list (FR-017).</summary>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page of teams.</returns>
    Task<PagedResponse<TeamRef>> ListAsync(PageRequest page, CancellationToken cancellationToken);

    /// <summary>Teams with their active member counts, for administrators (FR-018).</summary>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page of teams.</returns>
    Task<PagedResponse<AdminTeam>> ListWithMemberCountsAsync(PageRequest page, CancellationToken cancellationToken);

    #endregion
}
