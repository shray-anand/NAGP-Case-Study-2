using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Challenges.Models;
using TeamPulse.Challenges.Application.Enrollments.Queries;
using TeamPulse.Challenges.Application.Leaderboards.Models;
using TeamPulse.Challenges.Application.Validation;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Leaderboards;

namespace TeamPulse.Challenges.Application.Leaderboards.Queries;

/// <summary>
/// A challenge's team standings for every signed-in reader alike (US3, FR-015 to FR-018): the stored
/// standings through the <see cref="Leaderboard"/> policy, so a team below the minimum group size shows
/// no figures to anyone. Challenges are public, so an unknown ID is a plain <c>404</c>.
/// </summary>
public sealed class GetLeaderboardHandler
{
    #region Constants and fields

    /// <summary>Loads the challenge.</summary>
    private readonly IChallengeRepository _challenges;

    /// <summary>Reads the standings.</summary>
    private readonly IProgressQueries _progress;

    /// <summary>The clock, for the <c>today</c> tolerance.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>progress_read_failed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="challenges">Loads the challenge.</param>
    /// <param name="progress">Reads the standings.</param>
    /// <param name="time">The clock, for the <c>today</c> tolerance.</param>
    /// <param name="loggers">Creates the <see cref="ChallengeLog.Category"/> logger.</param>
    public GetLeaderboardHandler(IChallengeRepository challenges, IProgressQueries progress, TimeProvider time, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _challenges = challenges;
        _progress = progress;
        _time = time;
        _logger = loggers.CreateLogger(ChallengeLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Builds the leaderboard for the reader's <c>today</c>.</summary>
    /// <param name="query">The challenge and the raw <c>today</c>.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The leaderboard, field errors, not found, or unavailable.</returns>
    public async Task<Result<LeaderboardModel>> HandleAsync(GetLeaderboardQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!ChallengeCaller.TryFrom(caller, out _))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        if (ChallengeFieldRules.Today(query.Today, DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime), errors) is not { } today)
        {
            return Failure.Validation(errors);
        }

        var challenge = await _challenges.FindAsync(query.ChallengeId, cancellationToken);
        if (challenge is null)
        {
            return Failure.NotFound();
        }

        try
        {
            var standings = await _progress.ListStandingsAsync(challenge.Id, cancellationToken);
            return LeaderboardModel.From(Leaderboard.Build(challenge, standings, today));
        }
        catch (ProgressStoreUnavailableException ex)
        {
            ChallengeLog.ProgressReadFailed(_logger, ex.Kind);
            return Failure.Unavailable(GetMyProgressHandler.UnavailableDetail);
        }
    }

    #endregion
}
