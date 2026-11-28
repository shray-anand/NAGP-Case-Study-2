using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application;

/// <summary>
/// The one access rule for habits (data-model.md section 1 "Access", research R7). It looks only at
/// the caller's <c>sub</c> and <c>team_id</c>, never the role, so managing a team or being an
/// administrator grants nothing (FR-012). Every handler that loads a habit decides here.
/// </summary>
public static class HabitAccess
{
    #region Constants and fields

    /// <summary>The <c>403</c> detail for a teammate writing to a shared habit.</summary>
    public const string NotOwnerDetail = "Only the habit's owner can change it.";

    #endregion

    #region Public methods

    /// <summary>The caller's access to <paramref name="habit"/>.</summary>
    /// <param name="habit">The habit.</param>
    /// <param name="caller">The caller.</param>
    /// <returns>Owner, teammate (a shared active or completed habit of the caller's team), or none.</returns>
    public static HabitAccessLevel For(Habit habit, HabitCaller caller)
    {
        ArgumentNullException.ThrowIfNull(habit);
        ArgumentNullException.ThrowIfNull(caller);
        if (habit.OwnerId == caller.UserId)
        {
            return HabitAccessLevel.Owner;
        }

        var sharedWithTeam = habit.TeamId == caller.TeamId
            && habit.Visibility == Visibility.TeamShared
            && (habit.Status == HabitStatus.Active || habit.Status == HabitStatus.Completed);
        return sharedWithTeam ? HabitAccessLevel.Teammate : HabitAccessLevel.None;
    }

    /// <summary>The failure for reading, or null when the caller may read.</summary>
    /// <param name="level">The caller's access.</param>
    /// <returns>Null for owners and teammates; not found otherwise.</returns>
    public static Failure? ReadFailure(HabitAccessLevel level) => level == HabitAccessLevel.None ? Failure.NotFound() : null;

    /// <summary>The failure for changing, or null when the caller may change the habit.</summary>
    /// <param name="level">The caller's access.</param>
    /// <returns>Null for the owner; forbidden for a teammate; not found otherwise.</returns>
    public static Failure? WriteFailure(HabitAccessLevel level) => level switch
    {
        HabitAccessLevel.Owner => null,
        HabitAccessLevel.Teammate => Failure.Forbidden(NotOwnerDetail),
        _ => Failure.NotFound(),
    };

    #endregion
}
