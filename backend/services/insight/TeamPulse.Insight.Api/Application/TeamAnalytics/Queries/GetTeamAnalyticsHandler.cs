using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Insight.Application.Abstractions;
using TeamPulse.Insight.Application.Privacy;
using TeamPulse.Insight.Application.TeamAnalytics.Models;
using TeamPulse.Insight.Application.Validation;

namespace TeamPulse.Insight.Application.TeamAnalytics.Queries;

/// <summary>
/// A team's aggregates (US2, US4, FR-008 to FR-014, data-model.md section 9 <c>TeamAnalytics</c>). The
/// range is validated first, then <see cref="TeamAccess"/> decides before anything is read, then
/// <see cref="TeamAggregatePolicy"/> builds every figure. Nothing in the result identifies a member.
/// </summary>
public sealed class GetTeamAnalyticsHandler
{
    #region Constants and fields

    /// <summary>Reads the team's buckets.</summary>
    private readonly ITeamAnalyticsQueries _queries;

    /// <summary>The service's clock, for its UTC date.</summary>
    private readonly TimeProvider _clock;

    /// <summary>Writes <c>team_analytics_read</c>, <c>team_analytics_refused</c> and <c>analytics_read_failed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="queries">Reads the team's buckets.</param>
    /// <param name="clock">The service's clock.</param>
    /// <param name="loggers">Creates the <see cref="InsightLog.Category"/> logger.</param>
    public GetTeamAnalyticsHandler(ITeamAnalyticsQueries queries, TimeProvider clock, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _queries = queries;
        _clock = clock;
        _logger = loggers.CreateLogger(InsightLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Validates the range, checks access, reads the buckets and applies the policy.</summary>
    /// <param name="query">The team and the raw request values.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The analytics, field errors, forbidden, or unavailable.</returns>
    public async Task<Result<TeamAnalyticsModel>> HandleAsync(GetTeamAnalyticsQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(caller);
        var errors = new FieldErrors();
        var range = AnalyticsRangeRules.Validate(query.Today, query.From, query.To, query.ActivityType, _clock, errors);
        if (range is null)
        {
            return Failure.Validation(errors);
        }

        if (!TeamAccess.Allows(caller, query.TeamId))
        {
            InsightLog.TeamAnalyticsRefused(_logger, query.TeamId);
            return Failure.Forbidden(TeamAccess.RefusedDetail);
        }

        IReadOnlyList<TeamBucket> buckets;
        try
        {
            buckets = await _queries.ListBucketsAsync(query.TeamId, range.From, range.To, cancellationToken);
        }
        catch (AnalyticsStoreUnavailableException ex)
        {
            InsightLog.AnalyticsReadFailed(_logger, ex.Kind);
            return Failure.Unavailable(MemberAnalytics.Queries.GetMyAnalyticsHandler.UnavailableDetail);
        }

        InsightLog.TeamAnalyticsRead(_logger, query.TeamId);
        return TeamAggregatePolicy.Build(query.TeamId, range, buckets);
    }

    #endregion
}
