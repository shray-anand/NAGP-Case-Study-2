using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Habits.Application.Habits.Models;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application.Habits.Queries;

/// <summary>
/// Reads one habit for its owner or a teammate (FR-010, FR-011). Event Tracking calls this with the
/// member's own token before storing an entry (research R10).
/// </summary>
public sealed class GetHabitHandler
{
    #region Constants and fields

    /// <summary>Loads the habit.</summary>
    private readonly IHabitRepository _habits;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="habits">Loads the habit.</param>
    public GetHabitHandler(IHabitRepository habits)
    {
        _habits = habits;
    }

    #endregion

    #region Public methods

    /// <summary>The habit, if the caller may read it.</summary>
    /// <param name="query">The habit to read.</param>
    /// <param name="caller">The validated caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The habit, or not found for a habit that doesn't exist or isn't readable (FR-013).</returns>
    public async Task<Result<HabitModel>> HandleAsync(GetHabitQuery query, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!HabitCaller.TryFrom(caller, out var reader))
        {
            return Failure.Unauthorized();
        }

        var habit = await _habits.FindAsync(query.HabitId, cancellationToken);
        if (habit is null)
        {
            return Failure.NotFound();
        }

        var access = habit.AccessFor(reader.UserId, reader.TeamId);
        return HabitAccessFailures.ForRead(access) is { } failure
            ? failure
            : HabitModel.From(habit, access == HabitAccess.Owner);
    }

    #endregion
}
