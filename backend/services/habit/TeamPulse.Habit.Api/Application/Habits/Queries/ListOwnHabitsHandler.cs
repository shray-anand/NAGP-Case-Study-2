using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Habits.Application.Abstractions;
using TeamPulse.Habits.Application.Habits.Models;
using TeamPulse.Habits.Application.Validation;

namespace TeamPulse.Habits.Application.Habits.Queries;

/// <summary>The caller's own habits with search and filters, newest first (US1-5, FR-007).</summary>
public sealed class ListOwnHabitsHandler
{
    #region Constants and fields

    /// <summary>Reads the list.</summary>
    private readonly IHabitQueries _queries;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="queries">Reads the list.</param>
    public ListOwnHabitsHandler(IHabitQueries queries)
    {
        _queries = queries;
    }

    #endregion

    #region Public methods

    /// <summary>Lists one page of the caller's habits.</summary>
    /// <param name="query">The raw query values.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, or field errors.</returns>
    public async Task<Result<PagedResponse<HabitModel>>> HandleAsync(ListOwnHabitsQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!HabitCaller.TryFrom(caller, out var owner))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var filter = new HabitListFilter(
            HabitFieldRules.Search(query.Search, errors),
            HabitFieldRules.ActivityTypeFilter(query.ActivityType, errors),
            HabitFieldRules.StatusFilter(query.Statuses, errors));
        var page = HabitFieldRules.Paging(query.Page, query.PageSize, errors);
        if (errors.HasErrors)
        {
            return Failure.Validation(errors);
        }

        return await _queries.ListOwnAsync(owner.UserId, filter, page, cancellationToken);
    }

    #endregion
}
