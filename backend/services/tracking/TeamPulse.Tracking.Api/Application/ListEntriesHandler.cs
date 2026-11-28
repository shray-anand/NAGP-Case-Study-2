using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Tracking.Application.Validation;

namespace TeamPulse.Tracking.Application;

/// <summary>The caller's own activity history with filters (US4, FR-019, FR-020).</summary>
public sealed class ListEntriesHandler
{
    #region Constants and fields

    /// <summary>Reads the list.</summary>
    private readonly IEntryQueries _queries;

    /// <summary>The clock, for the default range.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="queries">Reads the list.</param>
    /// <param name="time">The clock, for the default range.</param>
    public ListEntriesHandler(IEntryQueries queries, TimeProvider time)
    {
        _queries = queries;
        _time = time;
    }

    #endregion

    #region Public methods

    /// <summary>Lists one page of the caller's entries.</summary>
    /// <param name="habitId">The raw habit filter.</param>
    /// <param name="activityType">The raw activity type filter.</param>
    /// <param name="status">The raw status filter.</param>
    /// <param name="from">The raw first day.</param>
    /// <param name="to">The raw last day.</param>
    /// <param name="page">The raw <c>page</c>.</param>
    /// <param name="pageSize">The raw <c>pageSize</c>.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, or field errors.</returns>
    public async Task<Result<PagedResponse<ActivityEntryView>>> HandleAsync(
        string? habitId,
        string? activityType,
        string? status,
        string? from,
        string? to,
        string? page,
        string? pageSize,
        CallerContext caller,
        CancellationToken cancellationToken)
    {
        if (!TrackingCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var utcToday = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var habit = TrackingFieldRules.HabitIdFilter(habitId, errors);
        var type = TrackingFieldRules.ActivityTypeFilter(activityType, errors);
        var entryStatus = TrackingFieldRules.StatusFilter(status, errors);
        var (start, end) = TrackingFieldRules.Range(from, to, utcToday, errors);
        var request = TrackingFieldRules.Paging(page, pageSize, errors);
        if (errors.HasErrors)
        {
            return Failure.Validation(errors);
        }

        return await _queries.ListAsync(member.UserId, new EntryListFilter(habit, type, entryStatus, start, end), request, cancellationToken);
    }

    #endregion
}
