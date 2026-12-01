using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Application.Entries.Models;
using TeamPulse.Tracking.Application.Streaks.Models;
using TeamPulse.Tracking.Application.Validation;

namespace TeamPulse.Tracking.Application.Streaks.Queries;

/// <summary>
/// The caller's streaks, a page at a time (US1, FR-019). Only habits with streak data are listed,
/// ordered by <c>habitId</c>; a habit that isn't listed has no streak yet. A member has at most a few
/// hundred habits, so the page is cut in memory from one partition read (research R8).
/// </summary>
public sealed class ListStreaksHandler
{
    #region Constants and fields

    /// <summary>Reads the store.</summary>
    private readonly IStreakQueries _queries;

    /// <summary>The clock, for the <c>today</c> tolerance.</summary>
    private readonly TimeProvider _time;

    /// <summary>Logs <c>streak_read_failed</c>.</summary>
    private readonly ILogger<ListStreaksHandler> _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="queries">Reads the store.</param>
    /// <param name="time">The clock, for the <c>today</c> tolerance.</param>
    /// <param name="logger">Logs <c>streak_read_failed</c>.</param>
    public ListStreaksHandler(IStreakQueries queries, TimeProvider time, ILogger<ListStreaksHandler> logger)
    {
        _queries = queries;
        _time = time;
        _logger = logger;
    }

    #endregion

    #region Public methods

    /// <summary>Lists one page of the caller's streaks for the member's day.</summary>
    /// <param name="query">The raw <c>today</c>, <c>page</c> and <c>pageSize</c>.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The page, field errors, or unavailable.</returns>
    public async Task<Result<PagedResponse<StreakModel>>> HandleAsync(ListStreaksQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!TrackingCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var today = TrackingFieldRules.Today(query.Today, DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime), errors);
        var page = TrackingFieldRules.Paging(query.Page, query.PageSize, errors);
        if (errors.HasErrors || today is not { } day)
        {
            return Failure.Validation(errors);
        }

        IReadOnlyList<StoredStreak> stored;
        try
        {
            stored = await _queries.ListAsync(member.UserId, cancellationToken);
        }
        catch (StreakStoreUnavailableException ex)
        {
            TrackingLog.StreakReadFailed(_logger, ex.Kind);
            return Failure.Unavailable(GetStreakHandler.UnavailableDetail);
        }

        var items = stored
            .OrderBy(s => s.HabitId.ToString("D"), StringComparer.Ordinal)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(s => StreakModel.From(s.HabitId, s.Snapshot, day))
            .ToList();
        return new PagedResponse<StreakModel>(items, page.Page, page.Size, stored.Count);
    }

    #endregion
}
