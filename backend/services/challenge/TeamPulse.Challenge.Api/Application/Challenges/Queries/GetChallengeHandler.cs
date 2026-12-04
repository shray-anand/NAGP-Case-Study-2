using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Challenges.Models;
using TeamPulse.Challenges.Application.Validation;

namespace TeamPulse.Challenges.Application.Challenges.Queries;

/// <summary>
/// One challenge for any signed-in caller, with its status, last day to join, and whether the caller
/// joined and can join (US1, US2, FR-003, FR-005). Challenges are public, so an unknown ID is a plain
/// <c>404</c>.
/// </summary>
public sealed class GetChallengeHandler
{
    #region Constants and fields

    /// <summary>Reads the challenge.</summary>
    private readonly IChallengeQueries _queries;

    /// <summary>The clock, for the <c>today</c> tolerance.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="queries">Reads the challenge.</param>
    /// <param name="time">The clock, for the <c>today</c> tolerance.</param>
    public GetChallengeHandler(IChallengeQueries queries, TimeProvider time)
    {
        _queries = queries;
        _time = time;
    }

    #endregion

    #region Public methods

    /// <summary>Reads the challenge for the caller's <c>today</c>.</summary>
    /// <param name="query">The challenge and the raw <c>today</c>.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The challenge, field errors, or not found.</returns>
    public async Task<Result<ChallengeModel>> HandleAsync(GetChallengeQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!ChallengeCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        if (ChallengeFieldRules.Today(query.Today, DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime), errors) is not { } today)
        {
            return Failure.Validation(errors);
        }

        var challenge = await _queries.GetAsync(query.ChallengeId, member.UserId, today, cancellationToken);
        return challenge is null ? Failure.NotFound() : challenge;
    }

    #endregion
}
