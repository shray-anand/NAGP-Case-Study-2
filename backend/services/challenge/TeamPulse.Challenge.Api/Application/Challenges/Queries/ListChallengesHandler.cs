using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Challenges.Models;
using TeamPulse.Challenges.Application.Validation;

namespace TeamPulse.Challenges.Application.Challenges.Queries;

/// <summary>
/// The challenge list with filters for every signed-in caller (US1, US2, FR-003, FR-004, FR-025):
/// statuses judged on the caller's <c>today</c>, the activity type, an overlapping date range, and the
/// caller's own joined flag. Active first, then upcoming, then ended.
/// </summary>
public sealed class ListChallengesHandler
{
    #region Constants and fields

    /// <summary>Reads the list.</summary>
    private readonly IChallengeQueries _queries;

    /// <summary>The clock, for the <c>today</c> tolerance.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="queries">Reads the list.</param>
    /// <param name="time">The clock, for the <c>today</c> tolerance.</param>
    public ListChallengesHandler(IChallengeQueries queries, TimeProvider time)
    {
        _queries = queries;
        _time = time;
    }

    #endregion

    #region Public methods

    /// <summary>Lists one page of challenges.</summary>
    /// <param name="query">The raw query values.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, or field errors.</returns>
    public async Task<Result<PagedResponse<ChallengeModel>>> HandleAsync(ListChallengesQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!ChallengeCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var today = ChallengeFieldRules.Today(query.Today, DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime), errors);
        var statuses = ChallengeFieldRules.StatusFilter(query.Statuses, errors);
        var activityType = ChallengeFieldRules.ActivityTypeFilter(query.ActivityType, errors);
        var (from, to) = ChallengeFieldRules.Range(query.From, query.To, errors);
        var joined = ChallengeFieldRules.Joined(query.Joined, errors);
        var page = ChallengeFieldRules.Paging(query.Page, query.PageSize, errors);
        if (errors.HasErrors || today is not { } day)
        {
            return Failure.Validation(errors);
        }

        var filter = new ChallengeListFilter(day, statuses, activityType, from, to, joined);
        return await _queries.ListAsync(filter, member.UserId, page, cancellationToken);
    }

    #endregion
}
