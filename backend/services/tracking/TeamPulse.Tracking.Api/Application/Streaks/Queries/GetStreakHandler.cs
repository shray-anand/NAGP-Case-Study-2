using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Application.Entries.Models;
using TeamPulse.Tracking.Application.Streaks.Models;
using TeamPulse.Tracking.Application.Validation;
using TeamPulse.Tracking.Domain.Streaks;

namespace TeamPulse.Tracking.Application.Streaks.Queries;

/// <summary>
/// One habit's streak for the caller (US1, FR-019 to FR-022). The read is keyed by the caller's
/// <c>sub</c>, so another person's habit, an unknown habit and a habit with no data all get the same
/// zero answer, and nothing reveals whether the habit exists. Roles grant nothing.
/// </summary>
public sealed class GetStreakHandler
{
    #region Constants and fields

    /// <summary>The problem detail when the store can't be reached.</summary>
    public const string UnavailableDetail = "Streaks are temporarily unavailable. Try again.";

    /// <summary>Reads the store.</summary>
    private readonly IStreakQueries _queries;

    /// <summary>The clock, for the <c>today</c> tolerance.</summary>
    private readonly TimeProvider _time;

    /// <summary>Logs <c>streak_read_failed</c>.</summary>
    private readonly ILogger<GetStreakHandler> _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="queries">Reads the store.</param>
    /// <param name="time">The clock, for the <c>today</c> tolerance.</param>
    /// <param name="logger">Logs <c>streak_read_failed</c>.</param>
    public GetStreakHandler(IStreakQueries queries, TimeProvider time, ILogger<GetStreakHandler> logger)
    {
        _queries = queries;
        _time = time;
        _logger = logger;
    }

    #endregion

    #region Public methods

    /// <summary>Reads the caller's streak for one habit, applying the lapse rule for the member's day.</summary>
    /// <param name="query">The habit and the raw <c>today</c>.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The streak (zeros when there is none), field errors, or unavailable.</returns>
    public async Task<Result<StreakModel>> HandleAsync(GetStreakQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!TrackingCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var today = TrackingFieldRules.Today(query.Today, DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime), errors);
        if (errors.HasErrors || today is not { } day)
        {
            return Failure.Validation(errors);
        }

        try
        {
            var snapshot = await _queries.GetAsync(member.UserId, query.HabitId, cancellationToken) ?? StreakSnapshot.Empty;
            return StreakModel.From(query.HabitId, snapshot, day);
        }
        catch (StreakStoreUnavailableException ex)
        {
            TrackingLog.StreakReadFailed(_logger, ex.Kind);
            return Failure.Unavailable(UnavailableDetail);
        }
    }

    #endregion
}
