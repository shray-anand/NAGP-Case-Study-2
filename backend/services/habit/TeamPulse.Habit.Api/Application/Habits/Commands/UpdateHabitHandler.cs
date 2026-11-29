using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Habits.Application.Abstractions;
using TeamPulse.Habits.Application.Habits.Models;
using TeamPulse.Habits.Application.Validation;
using TeamPulse.Habits.Domain.Common;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application.Habits.Commands;

/// <summary>
/// The owner changes a habit's name, description and visibility (US1-3, US1-4, FR-004). The activity
/// type may be sent back unchanged; a different one is a field error. Edits publish nothing (FR-021).
/// </summary>
public sealed class UpdateHabitHandler
{
    #region Constants and fields

    /// <summary>Loads the habit.</summary>
    private readonly IHabitRepository _habits;

    /// <summary>Saves the change.</summary>
    private readonly IHabitUnitOfWork _unitOfWork;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>habit_updated</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="habits">Loads the habit.</param>
    /// <param name="unitOfWork">Saves the change.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="HabitLog.Category"/> logger.</param>
    public UpdateHabitHandler(IHabitRepository habits, IHabitUnitOfWork unitOfWork, TimeProvider time, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _habits = habits;
        _unitOfWork = unitOfWork;
        _time = time;
        _logger = loggers.CreateLogger(HabitLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Edits the habit.</summary>
    /// <param name="command">The habit and the raw request fields.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>
    /// The habit after the change; field errors (including a changed activity type); forbidden for a
    /// teammate; not found; or a conflict for an archived habit or a concurrent change.
    /// </returns>
    public async Task<Result<HabitModel>> HandleAsync(UpdateHabitCommand command, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!HabitCaller.TryFrom(caller, out var editor))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var name = HabitFieldRules.Name(command.Name, errors);
        var description = HabitFieldRules.Description(command.Description, errors);
        var visibility = HabitFieldRules.Visibility(command.Visibility, errors);
        if (errors.HasErrors || name is null || visibility is null)
        {
            return Failure.Validation(errors);
        }

        var habit = await _habits.FindAsync(command.HabitId, cancellationToken);
        if (habit is null)
        {
            return Failure.NotFound();
        }

        if (HabitAccessFailures.ForWrite(habit.AccessFor(editor.UserId, editor.TeamId)) is { } denied)
        {
            return denied;
        }

        HabitFieldRules.UnchangedActivityType(command.ActivityType, habit.ActivityType, errors);
        if (errors.HasErrors)
        {
            return Failure.Validation(errors);
        }

        try
        {
            habit.Edit(name, description, visibility, _time.GetUtcNowToMicroseconds());
            await _unitOfWork.SaveAsync(cancellationToken);
        }
        catch (DomainException e) when (e.Rule == DomainRule.InvalidTransition)
        {
            return Failure.Conflict(e.Message);
        }
        catch (ConcurrencyConflictException)
        {
            return Failure.Conflict(ConcurrencyConflictException.Detail);
        }

        HabitLog.HabitUpdated(_logger, habit.Id);
        return HabitModel.From(habit, ownedByCaller: true);
    }

    #endregion
}
