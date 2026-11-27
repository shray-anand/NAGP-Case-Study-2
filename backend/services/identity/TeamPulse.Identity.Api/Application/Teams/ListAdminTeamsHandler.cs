using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Validation;

namespace TeamPulse.Identity.Application.Teams;

/// <summary>Teams with their active member counts, for administrators (US2, FR-018).</summary>
public sealed class ListAdminTeamsHandler
{
    #region Constants and fields

    /// <summary>Reads the teams.</summary>
    private readonly ITeamQueries _teams;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="teams">Reads the teams.</param>
    public ListAdminTeamsHandler(ITeamQueries teams)
    {
        _teams = teams;
    }

    #endregion

    #region Public methods

    /// <summary>Lists one page of teams.</summary>
    /// <param name="page">The raw <c>page</c>.</param>
    /// <param name="pageSize">The raw <c>pageSize</c>.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, or field errors.</returns>
    public async Task<Result<PagedResponse<AdminTeam>>> HandleAsync(string? page, string? pageSize, CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var request = FieldRules.Paging(page, pageSize, errors);
        if (errors.HasErrors)
        {
            return Failure.Validation(errors);
        }

        return await _teams.ListWithMemberCountsAsync(request, cancellationToken);
    }

    #endregion
}
