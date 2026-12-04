using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Challenges.Models;
using TeamPulse.Challenges.Application.Enrollments.Models;
using TeamPulse.Challenges.Application.Validation;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Common;
using TeamPulse.Challenges.Domain.Enrollments;

namespace TeamPulse.Challenges.Application.Enrollments.Commands;

/// <summary>
/// A member of any role joins a challenge as a member of their own team (US2, FR-005, FR-006). A new
/// enrollment and its <c>ChallengeJoined</c> commit together through the outbox. Joining again changes
/// and publishes nothing: the unique index makes a concurrent repeat answer <c>200</c> too. A delete that
/// commits first makes the join a <c>404</c> (research R2).
/// </summary>
public sealed class JoinChallengeHandler
{
    #region Constants and fields

    /// <summary>Loads the challenge.</summary>
    private readonly IChallengeRepository _challenges;

    /// <summary>Loads and adds enrollments.</summary>
    private readonly IEnrollmentRepository _enrollments;

    /// <summary>Saves the enrollment and its event.</summary>
    private readonly IChallengeUnitOfWork _unitOfWork;

    /// <summary>The clock, for the <c>today</c> tolerance and the join time.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>challenge_joined</c> and <c>challenge_join_refused</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="challenges">Loads the challenge.</param>
    /// <param name="enrollments">Loads and adds enrollments.</param>
    /// <param name="unitOfWork">Saves the enrollment and its event.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="ChallengeLog.Category"/> logger.</param>
    public JoinChallengeHandler(
        IChallengeRepository challenges, IEnrollmentRepository enrollments, IChallengeUnitOfWork unitOfWork, TimeProvider time, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _challenges = challenges;
        _enrollments = enrollments;
        _unitOfWork = unitOfWork;
        _time = time;
        _logger = loggers.CreateLogger(ChallengeLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Joins the challenge on the member's <c>today</c>, or returns the existing enrollment.</summary>
    /// <param name="command">The challenge and the raw <c>today</c>.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The enrollment and whether it is new; field errors; not found; or a conflict after the last day to join.</returns>
    public async Task<Result<JoinOutcome>> HandleAsync(JoinChallengeCommand command, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!ChallengeCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var now = _time.GetUtcNowToMicroseconds();
        var errors = new FieldErrors();
        if (ChallengeFieldRules.Today(command.Today, DateOnly.FromDateTime(now.UtcDateTime), errors) is not { } today)
        {
            return Failure.Validation(errors);
        }

        var challenge = await _challenges.FindAsync(command.ChallengeId, cancellationToken);
        if (challenge is null)
        {
            ChallengeLog.ChallengeJoinRefused(_logger, command.ChallengeId, ChallengeLog.ReasonNotFound);
            return Failure.NotFound();
        }

        if (await _enrollments.FindAsync(challenge.Id, member.UserId, cancellationToken) is { } existing)
        {
            return new JoinOutcome(EnrollmentModel.From(existing), Created: false);
        }

        Enrollment enrollment;
        try
        {
            enrollment = Enrollment.Join(challenge, member.UserId, member.TeamId, today, now);
        }
        catch (DomainException e) when (e.Rule == DomainRule.JoinClosed)
        {
            ChallengeLog.ChallengeJoinRefused(_logger, challenge.Id, ChallengeLog.ReasonClosed);
            return Failure.Conflict(e.Message);
        }

        _enrollments.Add(enrollment);
        try
        {
            await _unitOfWork.SaveAsync(cancellationToken);
        }
        catch (DuplicateEnrollmentException)
        {
            // A concurrent join by the same member committed first: answer as a repeat.
            var winner = await _enrollments.FindAsync(challenge.Id, member.UserId, cancellationToken)
                ?? throw new InvalidOperationException("The unique index refused the enrollment, but none exists.");
            return new JoinOutcome(EnrollmentModel.From(winner), Created: false);
        }
        catch (MissingChallengeException)
        {
            ChallengeLog.ChallengeJoinRefused(_logger, challenge.Id, ChallengeLog.ReasonNotFound);
            return Failure.NotFound();
        }

        ChallengeLog.ChallengeJoined(_logger, challenge.Id, enrollment.Id);
        return new JoinOutcome(EnrollmentModel.From(enrollment), Created: true);
    }

    #endregion
}
