using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Insight.Application.Abstractions;
using TeamPulse.Insight.Application.MemberAnalytics.Models;
using TeamPulse.Insight.Application.Validation;

namespace TeamPulse.Insight.Application.MemberAnalytics.Queries;

/// <summary>
/// The caller's own analytics (US1, FR-001 to FR-007, data-model.md section 9 <c>MemberAnalytics</c>). The
/// reads are keyed by the caller's <c>sub</c> only, so nobody reads another member's figures, whatever
/// their role (FR-012). Every figure is computed here, so the app computes none (FR-028).
/// </summary>
public sealed class GetMyAnalyticsHandler
{
    #region Constants and fields

    /// <summary>The problem detail when an analytics store can't be reached.</summary>
    public const string UnavailableDetail = "Analytics are temporarily unavailable. Try again.";

    /// <summary>Reads the caller's items.</summary>
    private readonly IMemberAnalyticsQueries _queries;

    /// <summary>The service's clock, for its UTC date.</summary>
    private readonly TimeProvider _clock;

    /// <summary>Writes <c>analytics_read_failed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="queries">Reads the caller's items.</param>
    /// <param name="clock">The service's clock.</param>
    /// <param name="loggers">Creates the <see cref="InsightLog.Category"/> logger.</param>
    public GetMyAnalyticsHandler(IMemberAnalyticsQueries queries, TimeProvider clock, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _queries = queries;
        _clock = clock;
        _logger = loggers.CreateLogger(InsightLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Validates the range, reads the caller's days and habits, and builds every figure.</summary>
    /// <param name="query">The raw request values.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The analytics, field errors, or unavailable.</returns>
    public async Task<Result<MemberAnalyticsModel>> HandleAsync(GetMyAnalyticsQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(caller);
        if (!Guid.TryParse(caller.UserId, out var userId))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var range = AnalyticsRangeRules.Validate(query.Today, query.From, query.To, query.ActivityType, _clock, errors);
        if (range is null)
        {
            return Failure.Validation(errors);
        }

        IReadOnlyList<MemberDayRecord> days;
        IReadOnlyList<HabitRunsRecord> habits;
        try
        {
            days = await _queries.ListDaysAsync(userId, range.From, range.To, cancellationToken);
            habits = await _queries.ListHabitRunsAsync(userId, cancellationToken);
        }
        catch (AnalyticsStoreUnavailableException ex)
        {
            InsightLog.AnalyticsReadFailed(_logger, ex.Kind);
            return Failure.Unavailable(UnavailableDetail);
        }

        return Build(range, days, habits);
    }

    #endregion

    #region Private methods

    /// <summary>Every field of <c>MemberAnalytics</c> from the stored items.</summary>
    private static MemberAnalyticsModel Build(AnalyticsRange range, IReadOnlyList<MemberDayRecord> stored, IReadOnlyList<HabitRunsRecord> habits)
    {
        var types = range.SelectedTypes;
        var dates = range.Dates;
        var selected = stored
            .Where(d => d.Date >= range.From && d.Date <= range.To && types.Contains(d.ActivityType, StringComparer.Ordinal))
            .ToList();

        var days = dates.Select(date => new MemberDayFigureModel(date, MemberFigureModel.Sum(selected.Where(d => d.Date == date)))).ToList();
        var perType = types
            .Select(type =>
            {
                var ofType = selected.Where(d => string.Equals(d.ActivityType, type, StringComparison.Ordinal)).ToList();
                return new MemberActivityTypeModel(
                    type,
                    MemberFigureModel.Sum(ofType),
                    dates.Select(date => new MemberDayFigureModel(date, MemberFigureModel.Sum(ofType.Where(d => d.Date == date)))).ToList(),
                    StreakTrend.For(habits, type, range.From, range.To));
            })
            .ToList();
        return new MemberAnalyticsModel(range.From, range.To, range.ActivityType, MemberFigureModel.Sum(selected), days, perType);
    }

    #endregion
}
