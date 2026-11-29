using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Application.Entries.Models;
using TeamPulse.Tracking.Application.Validation;

namespace TeamPulse.Tracking.Application.Entries.Queries;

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
    /// <param name="query">The raw query values.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, or field errors.</returns>
    public async Task<Result<PagedResponse<ActivityEntryModel>>> HandleAsync(ListEntriesQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!TrackingCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var utcToday = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var habit = TrackingFieldRules.HabitIdFilter(query.HabitId, errors);
        var type = TrackingFieldRules.ActivityTypeFilter(query.ActivityType, errors);
        var status = TrackingFieldRules.StatusFilter(query.Status, errors);
        var (from, to) = TrackingFieldRules.Range(query.From, query.To, utcToday, errors);
        var page = TrackingFieldRules.Paging(query.Page, query.PageSize, errors);
        if (errors.HasErrors)
        {
            return Failure.Validation(errors);
        }

        return await _queries.ListAsync(member.UserId, new EntryListFilter(habit, type, status, from, to), page, cancellationToken);
    }

    #endregion
}
