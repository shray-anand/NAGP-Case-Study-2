using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Habits.Application.Abstractions;
using TeamPulse.Habits.Application.Habits.Models;
using TeamPulse.Habits.Application.Validation;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application.Habits.Commands;

/// <summary>
/// A member creates a habit (US1, FR-001 to FR-003, FR-008, FR-009). The habit and its
/// <c>HabitCreated</c> event commit together. The active count and the insert run in one serializable
/// unit, so the 50-active limit holds under concurrent requests.
/// </summary>
public sealed class CreateHabitHandler
{
    #region Constants and fields

    /// <summary>The <c>409</c> detail when the caller already has 50 active habits.</summary>
    public const string ActiveLimitDetail = "You can have at most 50 active habits.";

    /// <summary>Counts and adds habits.</summary>
    private readonly IHabitRepository _habits;

    /// <summary>The serializable unit and the save.</summary>
    private readonly IHabitUnitOfWork _unitOfWork;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>habit_created</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="habits">Counts and adds habits.</param>
    /// <param name="unitOfWork">The serializable unit and the save.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="HabitLog.Category"/> logger.</param>
    public CreateHabitHandler(IHabitRepository habits, IHabitUnitOfWork unitOfWork, TimeProvider time, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _habits = habits;
        _unitOfWork = unitOfWork;
        _time = time;
        _logger = loggers.CreateLogger(HabitLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Creates an active habit owned by the caller, in the caller's team.</summary>
    /// <param name="command">The raw request fields.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The new habit; field errors; or a conflict at the active limit.</returns>
    public async Task<Result<HabitModel>> HandleAsync(CreateHabitCommand command, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!HabitCaller.TryFrom(caller, out var owner))
        {
            return Failure.Unauthorized();
        }

        var errors = new FieldErrors();
        var name = HabitFieldRules.Name(command.Name, errors);
        var description = HabitFieldRules.Description(command.Description, errors);
        var activityType = HabitFieldRules.ActivityType(command.ActivityType, errors);
        var visibility = HabitFieldRules.VisibilityOrPrivate(command.Visibility, errors);
        if (errors.HasErrors || name is null || activityType is null || visibility is null)
        {
            return Failure.Validation(errors);
        }

        var result = await _unitOfWork.ExecuteSerializableAsync<Result<HabitModel>>(
            async ct =>
            {
                if (await _habits.CountActiveAsync(owner.UserId, ct) >= Habit.ActiveLimit)
                {
                    return Failure.Conflict(ActiveLimitDetail);
                }

                var habit = Habit.Create(owner.UserId, owner.TeamId, name, description, activityType, visibility, _time.GetUtcNowToMicroseconds());
                _habits.Add(habit);
                await _unitOfWork.SaveAsync(ct);
                return HabitModel.From(habit, ownedByCaller: true);
            },
            cancellationToken);

        if (result.IsSuccess)
        {
            HabitLog.HabitCreated(_logger, result.Value!.Id);
        }

        return result;
    }

    #endregion
}
