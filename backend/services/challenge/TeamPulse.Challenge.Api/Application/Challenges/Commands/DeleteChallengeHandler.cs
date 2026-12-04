using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Challenges.Models;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Common;

namespace TeamPulse.Challenges.Application.Challenges.Commands;

/// <summary>
/// An administrator deletes a challenge nobody has joined (US1, FR-003, clarification Q4). The
/// aggregate refuses once anyone has joined, which gives the readable <c>409</c>; the enrollments'
/// foreign key refuses a delete racing a first join, so exactly one of them succeeds (research R2).
/// Deleting publishes no event.
/// </summary>
public sealed class DeleteChallengeHandler
{
    #region Constants and fields

    /// <summary>Loads and deletes the challenge.</summary>
    private readonly IChallengeRepository _challenges;

    /// <summary>Tells whether anybody has joined.</summary>
    private readonly IChallengeQueries _queries;

    /// <summary>Writes <c>challenge_deleted</c> and <c>challenge_delete_refused</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="challenges">Loads and deletes the challenge.</param>
    /// <param name="queries">Tells whether anybody has joined.</param>
    /// <param name="loggers">Creates the <see cref="ChallengeLog.Category"/> logger.</param>
    public DeleteChallengeHandler(IChallengeRepository challenges, IChallengeQueries queries, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _challenges = challenges;
        _queries = queries;
        _logger = loggers.CreateLogger(ChallengeLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Deletes the challenge when the caller is an administrator and nobody has joined.</summary>
    /// <param name="command">The challenge.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>Success; forbidden; not found; or a conflict once anybody has joined.</returns>
    public async Task<Result<bool>> HandleAsync(DeleteChallengeCommand command, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!ChallengeCaller.TryFrom(caller, out var administrator))
        {
            return Failure.Unauthorized();
        }

        if (!administrator.IsAdministrator)
        {
            return Failure.Forbidden(ChallengeCaller.AdministratorsOnlyDetail);
        }

        var challenge = await _challenges.FindAsync(command.ChallengeId, cancellationToken);
        if (challenge is null)
        {
            return Failure.NotFound();
        }

        try
        {
            challenge.EnsureDeletable(await _queries.HasParticipantsAsync(challenge.Id, cancellationToken));
        }
        catch (DomainException e) when (e.Rule == DomainRule.HasParticipants)
        {
            ChallengeLog.ChallengeDeleteRefused(_logger, challenge.Id);
            return Failure.Conflict(e.Message);
        }

        switch (await _challenges.DeleteAsync(challenge.Id, cancellationToken))
        {
            case ChallengeDeletion.Deleted:
                ChallengeLog.ChallengeDeleted(_logger, challenge.Id);
                return true;
            case ChallengeDeletion.HasParticipants:
                // A first join committed between the check and the delete.
                ChallengeLog.ChallengeDeleteRefused(_logger, challenge.Id);
                return Failure.Conflict(Challenge.HasParticipantsDetail);
            default:
                return Failure.NotFound();
        }
    }

    #endregion
}
