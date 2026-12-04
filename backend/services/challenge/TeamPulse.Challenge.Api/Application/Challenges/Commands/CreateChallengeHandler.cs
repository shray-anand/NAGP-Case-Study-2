using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Challenges.Models;
using TeamPulse.Challenges.Application.Validation;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Common;

namespace TeamPulse.Challenges.Application.Challenges.Commands;

/// <summary>
/// An administrator creates a challenge (US1, FR-001, FR-002). Other roles get <c>403</c> before any
/// validation, so nothing about the request is evaluated for them (FR-031). Creating publishes no event.
/// </summary>
public sealed class CreateChallengeHandler
{
    #region Constants and fields

    /// <summary>Adds the challenge.</summary>
    private readonly IChallengeRepository _challenges;

    /// <summary>Saves it.</summary>
    private readonly IChallengeUnitOfWork _unitOfWork;

    /// <summary>The clock, for the <c>today</c> tolerance and the creation time.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>challenge_created</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="challenges">Adds the challenge.</param>
    /// <param name="unitOfWork">Saves it.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="ChallengeLog.Category"/> logger.</param>
    public CreateChallengeHandler(IChallengeRepository challenges, IChallengeUnitOfWork unitOfWork, TimeProvider time, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _challenges = challenges;
        _unitOfWork = unitOfWork;
        _time = time;
        _logger = loggers.CreateLogger(ChallengeLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Creates the challenge when the caller is an administrator and every field is valid.</summary>
    /// <param name="command">The raw request values.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The new challenge for the administrator's <c>today</c>; forbidden; or field errors.</returns>
    public async Task<Result<ChallengeModel>> HandleAsync(CreateChallengeCommand command, CallerContext caller, CancellationToken cancellationToken)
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

        var now = _time.GetUtcNowToMicroseconds();
        var errors = new FieldErrors();
        var today = ChallengeFieldRules.Today(command.Today, DateOnly.FromDateTime(now.UtcDateTime), errors);
        var name = ChallengeFieldRules.Name(command.Name, errors);
        var description = ChallengeFieldRules.Description(command.Description, errors);
        var activityType = ChallengeFieldRules.ActivityType(command.ActivityType, errors);
        var start = ChallengeFieldRules.StartDate(command.StartDate, today, errors);
        var end = ChallengeFieldRules.EndDate(command.EndDate, start, errors);
        var target = ChallengeFieldRules.Target(command.Target, start, end, errors);
        if (errors.HasErrors || today is not { } day || name is null || activityType is null
            || start is not { } first || end is not { } last || target is not { } goal)
        {
            return Failure.Validation(errors);
        }

        Challenge challenge;
        try
        {
            challenge = Challenge.Create(name, description, activityType, first, last, goal, administrator.UserId, day, now);
        }
        catch (DomainException e) when (e.Rule is not null and not DomainRule.InvalidValue)
        {
            // The field rules ran first, so this is the domain's backstop agreeing with them.
            return Failure.Validation(FieldFor(e.Rule.Value), e.Message);
        }

        _challenges.Add(challenge);
        await _unitOfWork.SaveAsync(cancellationToken);
        ChallengeLog.ChallengeCreated(_logger, challenge.Id);
        return ChallengeModel.From(challenge, joined: false, day);
    }

    #endregion

    #region Private methods

    /// <summary>The request field a creation rule belongs to.</summary>
    private static string FieldFor(DomainRule rule) => rule switch
    {
        DomainRule.StartsInPast => "startDate",
        DomainRule.TargetOutOfRange => "target",
        _ => "endDate",
    };

    #endregion
}
