using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Tracking.Application.Habits;
using TeamPulse.Tracking.Application.Validation;
using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Application;

/// <summary>
/// A member logs one day of one of their habits as done or missed, or changes that day (US2, FR-014 to
/// FR-018). In order: the field rules, the Habit lookup with the caller's own token, the logging window,
/// then load-or-create. A lost race with a concurrent request for the same day is retried once, so the
/// member never sees an error for it (research R9).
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
    /// <param name="habitId">The habit.</param>
    /// <param name="activityDate">The raw <c>YYYY-MM-DD</c> day.</param>
    /// <param name="status">The raw status: done or missed.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>
    /// The entry and whether it was created; field errors; or the lookup's 401, 403, 404, 409 or 503.
    /// </returns>
    public async Task<Result<LoggedEntry>> HandleAsync(
        Guid habitId, string? activityDate, string? status, CallerContext caller, CancellationToken cancellationToken)
    {
        if (!TrackingCaller.TryFrom(caller, out var member))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var date = TrackingFieldRules.ActivityDate(activityDate, errors);
        var entryStatus = TrackingFieldRules.Status(status, errors);
        if (errors.HasErrors || date is not { } day || entryStatus is null)
        {
            return Failure.Validation(errors);
        }

        var lookup = await _habits.FindAsync(habitId, cancellationToken);
        if (LookupFailure(habitId, lookup) is { } refused)
        {
            return refused;
        }

        var habit = lookup.Habit!;
        var utcToday = DateOnly.FromDateTime(_time.GetUtcNowToMicroseconds().UtcDateTime);
        if (!LoggingWindow.Allows(day, habit.CreatedAt, utcToday))
        {
            return Failure.Validation("activityDate", LoggingWindow.Message);
        }

        var activityType = ActivityType.Parse(habit.ActivityType);
        try
        {
            return await LogAsync(member, habitId, activityType, day, entryStatus, cancellationToken);
        }
        catch (Exception e) when (e is DuplicateKeyException or ConcurrencyConflictException)
        {
            // A concurrent request for the same day won. Start again from its result: the entry now
            // exists, so this request changes it or does nothing.
            _unitOfWork.Reset();
            return await LogAsync(member, habitId, activityType, day, entryStatus, cancellationToken);
        }
    }

    #endregion

    #region Private methods

    /// <summary>The failure for a lookup that doesn't allow logging, or null when the caller may log (research R10).</summary>
    private Failure? LookupFailure(Guid habitId, HabitLookupResult lookup)
    {
        switch (lookup.Outcome)
        {
            case HabitLookupOutcome.NotFound:
                return Failure.NotFound();
            case HabitLookupOutcome.Unauthorized:
                return Failure.Unauthorized();
            case HabitLookupOutcome.Unavailable:
                TrackingLog.HabitLookupFailed(_logger, habitId, lookup.FailureKind ?? HabitLookupResult.ServerError);
                return Failure.Unavailable(UnavailableDetail);
        }

        var habit = lookup.Habit!;
        if (!habit.OwnedByCaller)
        {
            return Failure.Forbidden(NotOwnerDetail);
        }

        return habit.Status == "active" ? null : Failure.Conflict(NotActiveDetail);
    }

    /// <summary>Creates the day's entry or changes its status, and saves when something changed.</summary>
    private async Task<LoggedEntry> LogAsync(
        TrackingCaller member, Guid habitId, ActivityType activityType, DateOnly day, EntryStatus status, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNowToMicroseconds();
        var entry = await _entries.FindAsync(habitId, day, cancellationToken);
        bool created;
        bool changed;
        if (entry is null)
        {
            entry = ActivityEntry.Log(member.UserId, member.TeamId, habitId, activityType, day, status, now);
            _entries.Add(entry);
            created = changed = true;
        }
        else
        {
            created = false;
            changed = entry.ChangeStatus(status, now);
        }

        if (changed)
        {
            await _unitOfWork.SaveAsync(cancellationToken);
        }

        TrackingLog.ActivityLogged(_logger, entry.Id, habitId, changed);
        return new LoggedEntry(ActivityEntryView.From(entry), created);
    }

    #endregion
}
