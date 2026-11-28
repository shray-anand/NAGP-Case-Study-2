using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Habits.Application.Validation;

namespace TeamPulse.Habits.Application;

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
    /// <param name="q">The raw search text.</param>
    /// <param name="activityType">The raw activity type filter.</param>
    /// <param name="statuses">The raw, repeatable status filter; active and completed when absent.</param>
    /// <param name="page">The raw <c>page</c>.</param>
    /// <param name="pageSize">The raw <c>pageSize</c>.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, or field errors.</returns>
    public async Task<Result<PagedResponse<HabitView>>> HandleAsync(
        string? q,
        string? activityType,
        IReadOnlyCollection<string?>? statuses,
        string? page,
        string? pageSize,
        CallerContext caller,
        CancellationToken cancellationToken)
    {
        if (!HabitCaller.TryFrom(caller, out var owner))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var filter = new HabitListFilter(
            HabitFieldRules.Search(q, errors),
            HabitFieldRules.ActivityTypeFilter(activityType, errors),
            HabitFieldRules.StatusFilter(statuses, errors));
        var request = HabitFieldRules.Paging(page, pageSize, errors);
        if (errors.HasErrors)
        {
            return Failure.Validation(errors);
        }

        return await _queries.ListOwnAsync(owner.UserId, filter, request, cancellationToken);
    }

    #endregion
}
