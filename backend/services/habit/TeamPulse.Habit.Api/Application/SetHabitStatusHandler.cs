using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Habits.Application.Validation;
using TeamPulse.Habits.Domain.Common;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application;

/// <summary>
/// The owner completes or archives a habit (US1, US3, FR-005, FR-006). A real change publishes
/// <c>HabitCompleted</c> or <c>HabitArchived</c> in the same transaction; repeating the current status
/// changes nothing and publishes nothing.
/// </summary>
public sealed class SetHabitStatusHandler
{
    #region Constants and fields

    /// <summary>Loads the habit.</summary>
    private readonly IHabitRepository _habits;

    /// <summary>Saves the change and its event.</summary>
    private readonly IHabitUnitOfWork _unitOfWork;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>habit_status_changed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="habits">Loads the habit.</param>
    /// <param name="unitOfWork">Saves the change and its event.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="HabitLog.Category"/> logger.</param>
    public SetHabitStatusHandler(IHabitRepository habits, IHabitUnitOfWork unitOfWork, TimeProvider time, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _habits = habits;
        _unitOfWork = unitOfWork;
        _time = time;
        _logger = loggers.CreateLogger(HabitLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Moves the habit to <paramref name="status"/>.</summary>
    /// <param name="habitId">The habit ID.</param>
    /// <param name="status">The raw target status: completed or archived.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>
    /// The habit after the change; a field error; forbidden for a teammate; not found; or a conflict for
    /// a transition that isn't allowed or a concurrent change.
    /// </returns>
    public async Task<Result<HabitView>> HandleAsync(Guid habitId, string? status, CallerContext caller, CancellationToken cancellationToken)
    {
        if (!HabitCaller.TryFrom(caller, out var editor))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var target = HabitFieldRules.TargetStatus(status, errors);
        if (errors.HasErrors || target is null)
        {
            return Failure.Validation(errors);
        }

        var habit = await _habits.FindAsync(habitId, cancellationToken);
        if (habit is null)
        {
            return Failure.NotFound();
        }

        if (HabitAccess.WriteFailure(HabitAccess.For(habit, editor)) is { } denied)
        {
            return denied;
        }

        bool changed;
        try
        {
            var now = _time.GetUtcNowToMicroseconds();
            changed = target == HabitStatus.Completed
                ? habit.Complete(DateOnly.FromDateTime(now.UtcDateTime), now)
                : habit.Archive(now);
            if (changed)
            {
                await _unitOfWork.SaveAsync(cancellationToken);
            }
        }
        catch (DomainException e) when (e.Rule == DomainRule.InvalidTransition)
        {
            return Failure.Conflict(e.Message);
        }
        catch (ConcurrencyConflictException)
        {
            return Failure.Conflict(ConcurrencyConflictException.Detail);
        }

        if (changed)
        {
            HabitLog.HabitStatusChanged(_logger, habit.Id);
        }

        return HabitView.From(habit, ownedByCaller: true);
    }

    #endregion
}
