using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Application.Entries.Models;
using TeamPulse.Tracking.Application.Validation;
using TeamPulse.Tracking.Domain.Common;
using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Application.Entries.Commands;

/// <summary>
/// A member logs one day of one of their habits as done or missed, or changes that day (US2, FR-014 to
/// FR-018). The field rules come first, then the Habit lookup with the caller's own token, then
/// load-or-create; the <see cref="ActivityEntry"/> aggregate enforces who may log, which habits and
/// which days. A lost race with a concurrent request for the same day is retried once, so the member
/// never sees an error for it (research R9).
/// </summary>
public sealed class LogActivityHandler
{
    #region Constants and fields

    /// <summary>The <c>403</c> detail for a teammate's shared habit (US2-6).</summary>
    public const string NotOwnerDetail = "Only the habit's owner can log it.";

    /// <summary>The <c>409</c> detail for a completed or archived habit (US2-5).</summary>
    public const string NotActiveDetail = "This habit is no longer active.";

    /// <summary>The <c>503</c> detail when Habit can't be reached (US2-7).</summary>
    public const string UnavailableDetail = "Couldn't check the habit right now. Try again.";

    /// <summary>Asks Habit about the habit.</summary>
    private readonly IHabitLookup _habits;

    /// <summary>Loads and adds entries.</summary>
    private readonly IActivityEntryRepository _entries;

    /// <summary>Saves the entry and its event.</summary>
    private readonly ITrackingUnitOfWork _unitOfWork;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>activity_logged</c> and <c>habit_lookup_failed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="habits">Asks Habit about the habit.</param>
    /// <param name="entries">Loads and adds entries.</param>
    /// <param name="unitOfWork">Saves the entry and its event.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="TrackingLog.Category"/> logger.</param>
    public LogActivityHandler(
        IHabitLookup habits, IActivityEntryRepository entries, ITrackingUnitOfWork unitOfWork, TimeProvider time, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _habits = habits;
        _entries = entries;
        _unitOfWork = unitOfWork;
        _time = time;
        _logger = loggers.CreateLogger(TrackingLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Logs the day.</summary>
    /// <param name="command">The habit, the raw day and the raw status.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The entry and whether it was created; field errors; or 401, 403, 404, 409 or 503.</returns>
    public async Task<Result<LoggedEntry>> HandleAsync(LogActivityCommand command, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!TrackingCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var date = TrackingFieldRules.ActivityDate(command.ActivityDate, errors);
        var status = TrackingFieldRules.Status(command.Status, errors);
        if (errors.HasErrors || date is not { } day || status is null)
        {
            return Failure.Validation(errors);
        }

        var lookup = await _habits.FindAsync(command.HabitId, cancellationToken);
        switch (lookup.Outcome)
        {
            case HabitLookupOutcome.NotFound:
                return Failure.NotFound();
            case HabitLookupOutcome.Unauthorized:
                return Failure.Unauthorized();
            case HabitLookupOutcome.Unavailable:
                TrackingLog.HabitLookupFailed(_logger, command.HabitId, lookup.FailureKind ?? HabitLookupResult.ServerError);
                return Failure.Unavailable(UnavailableDetail);
        }

        try
        {
            return await LogAsync(member, lookup.Habit!, day, status, cancellationToken);
        }
        catch (Exception e) when (e is DuplicateKeyException or ConcurrencyConflictException)
        {
            // A concurrent request for the same day won. Start again from its result: the entry now
            // exists, so this request changes it or does nothing.
            _unitOfWork.Reset();
            return await LogAsync(member, lookup.Habit!, day, status, cancellationToken);
        }
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Creates the day's entry or changes its status, and saves when something changed. A rule the
    /// aggregate refuses becomes the matching failure.
    /// </summary>
    private async Task<Result<LoggedEntry>> LogAsync(
        TrackingCaller member, TrackedHabit habit, DateOnly day, EntryStatus status, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNowToMicroseconds();
        var entry = await _entries.FindAsync(habit.Id, day, cancellationToken);
        bool created;
        bool changed;
        try
        {
            if (entry is null)
            {
                entry = ActivityEntry.Log(member.UserId, member.TeamId, habit, day, status, now);
                _entries.Add(entry);
                created = changed = true;
            }
            else
            {
                created = false;
                changed = entry.ChangeStatus(status, habit, now);
            }
        }
        catch (DomainException e)
        {
            return e.Rule switch
            {
                DomainRule.NotHabitOwner => Failure.Forbidden(NotOwnerDetail),
                DomainRule.HabitNotActive => Failure.Conflict(NotActiveDetail),
                DomainRule.OutsideLoggingWindow => Failure.Validation("activityDate", LoggingWindow.Message),
                _ => throw new InvalidOperationException("The entry refused a change for an unexpected reason.", e),
            };
        }

        if (changed)
        {
            await _unitOfWork.SaveAsync(cancellationToken);
        }

        TrackingLog.ActivityLogged(_logger, entry.Id, habit.Id, changed);
        return new LoggedEntry(ActivityEntryModel.From(entry), created);
    }

    #endregion
}
