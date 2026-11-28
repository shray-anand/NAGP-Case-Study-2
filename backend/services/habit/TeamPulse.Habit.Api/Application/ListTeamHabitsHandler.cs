using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Habits.Application.Validation;

namespace TeamPulse.Habits.Application;

/// <summary>
/// The habits the caller's teammates share with the team (US5): active or completed, never private,
/// archived, another team's or the caller's own. The role is never consulted (FR-012).
/// </summary>
public sealed class ListTeamHabitsHandler
{
    #region Constants and fields

    /// <summary>Reads the list.</summary>
    private readonly IHabitQueries _queries;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="queries">Reads the list.</param>
    public ListTeamHabitsHandler(IHabitQueries queries)
    {
        _queries = queries;
    }

    #endregion

    #region Public methods

    /// <summary>Lists one page of teammates' shared habits.</summary>
    /// <param name="q">The raw search text.</param>
    /// <param name="activityType">The raw activity type filter.</param>
    /// <param name="page">The raw <c>page</c>.</param>
    /// <param name="pageSize">The raw <c>pageSize</c>.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, or field errors.</returns>
    public async Task<Result<PagedResponse<TeamHabitView>>> HandleAsync(
        string? q, string? activityType, string? page, string? pageSize, CallerContext caller, CancellationToken cancellationToken)
    {
        if (!HabitCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var filter = new HabitListFilter(HabitFieldRules.Search(q, errors), HabitFieldRules.ActivityTypeFilter(activityType, errors), []);
        var request = HabitFieldRules.Paging(page, pageSize, errors);
        if (errors.HasErrors)
        {
            return Failure.Validation(errors);
        }

        return await _queries.ListTeamAsync(member, filter, request, cancellationToken);
    }

    #endregion
}
