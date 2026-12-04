using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Challenges.Models;
using TeamPulse.Challenges.Application.Enrollments.Models;

namespace TeamPulse.Challenges.Application.Enrollments.Queries;

/// <summary>
/// The caller's own progress in one challenge (US3, FR-019 to FR-021). The read is keyed by the caller's
/// <c>sub</c>, so a challenge they haven't joined, an unknown challenge and a join not processed yet all
/// answer zeros, and nothing reveals anybody else's progress. Roles grant nothing (FR-020).
/// </summary>
public sealed class GetMyProgressHandler
{
    #region Constants and fields

    /// <summary>The problem detail when the progress store can't be reached.</summary>
    public const string UnavailableDetail = "Progress is temporarily unavailable. Try again.";

    /// <summary>Reads the store.</summary>
    private readonly IProgressQueries _progress;

    /// <summary>Writes <c>progress_read_failed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="progress">Reads the store.</param>
    /// <param name="loggers">Creates the <see cref="ChallengeLog.Category"/> logger.</param>
    public GetMyProgressHandler(IProgressQueries progress, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _progress = progress;
        _logger = loggers.CreateLogger(ChallengeLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Reads the caller's progress, or zeros.</summary>
    /// <param name="query">The challenge.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The progress, or unavailable.</returns>
    public async Task<Result<ProgressModel>> HandleAsync(GetMyProgressQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!ChallengeCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        try
        {
            var stored = await _progress.GetProgressAsync(member.UserId, query.ChallengeId, cancellationToken);
            return new ProgressModel(query.ChallengeId, stored?.CountedDays ?? 0, stored?.PercentComplete ?? 0);
        }
        catch (ProgressStoreUnavailableException ex)
        {
            ChallengeLog.ProgressReadFailed(_logger, ex.Kind);
            return Failure.Unavailable(UnavailableDetail);
        }
    }

    #endregion
}
