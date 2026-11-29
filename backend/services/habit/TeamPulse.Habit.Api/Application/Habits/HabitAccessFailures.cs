using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application.Habits;

/// <summary>
/// Turns the domain's access decision (<see cref="Habit.AccessFor"/>) into the failure a use case
/// returns: a habit the caller can't see is not found (FR-013); a teammate who can see it but tries
/// to change it is forbidden.
/// </summary>
public static class HabitAccessFailures
{
    #region Constants and fields

    /// <summary>The <c>403</c> detail for a teammate writing to a shared habit.</summary>
    public const string NotOwnerDetail = "Only the habit's owner can change it.";

    #endregion

    #region Public methods

    /// <summary>The failure for reading, or null when the caller may read.</summary>
    /// <param name="access">The caller's access.</param>
    /// <returns>Null for owners and teammates; not found otherwise.</returns>
    public static Failure? ForRead(HabitAccess access) => access == HabitAccess.None ? Failure.NotFound() : null;

    /// <summary>The failure for changing, or null when the caller may change the habit.</summary>
    /// <param name="access">The caller's access.</param>
    /// <returns>Null for the owner; forbidden for a teammate; not found otherwise.</returns>
    public static Failure? ForWrite(HabitAccess access) => access switch
    {
        HabitAccess.Owner => null,
        HabitAccess.Teammate => Failure.Forbidden(NotOwnerDetail),
        _ => Failure.NotFound(),
    };

    #endregion
}
