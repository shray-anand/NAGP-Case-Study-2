using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Badges.Models;
using TeamPulse.Challenges.Application.Challenges.Models;
using TeamPulse.Challenges.Application.Enrollments.Queries;
using TeamPulse.Challenges.Domain.Badges;

namespace TeamPulse.Challenges.Application.Badges.Queries;

/// <summary>
/// The badge catalog with the caller's earned dates (US4, FR-022, FR-024). The awards are read from the
/// caller's own partition only, so nobody, in any role, can read another person's badges.
/// </summary>
public sealed class GetMyBadgesHandler
{
    #region Constants and fields

    /// <summary>The problem detail when the progress store can't be reached.</summary>
    public const string UnavailableDetail = "Badges are temporarily unavailable. Try again.";

    /// <summary>Reads the caller's awards.</summary>
    private readonly IProgressQueries _progress;

    /// <summary>Writes <c>progress_read_failed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="progress">Reads the caller's awards.</param>
    /// <param name="loggers">Creates the <see cref="ChallengeLog.Category"/> logger.</param>
    public GetMyBadgesHandler(IProgressQueries progress, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _progress = progress;
        _logger = loggers.CreateLogger(ChallengeLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Reads the caller's collection.</summary>
    /// <param name="query">The (empty) query.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Every catalog badge with the caller's dates, or unavailable.</returns>
    public async Task<Result<BadgeCollectionModel>> HandleAsync(GetMyBadgesQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!ChallengeCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        try
        {
            var earned = await _progress.ListBadgesAsync(member.UserId, cancellationToken);
            return BadgeCollectionModel.From(BadgeCatalog.Default, earned);
        }
        catch (ProgressStoreUnavailableException ex)
        {
            ChallengeLog.ProgressReadFailed(_logger, ex.Kind);
            return Failure.Unavailable(UnavailableDetail);
        }
    }

    #endregion
}
