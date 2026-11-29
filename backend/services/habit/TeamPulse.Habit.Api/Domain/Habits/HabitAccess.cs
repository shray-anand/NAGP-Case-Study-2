namespace TeamPulse.Habits.Domain.Habits;

/// <summary>
/// What a member may do with one habit (data-model.md section 1 "Access"), decided by
/// <see cref="Habit.AccessFor"/>. Only the member's ID and team count, never their role (FR-012).
/// </summary>
public enum HabitAccess
{
    /// <summary>Nothing: the habit is treated exactly like one that doesn't exist (FR-013).</summary>
    None,

    /// <summary>Read only: a teammate reading a shared habit that is active or completed.</summary>
    Teammate,

    /// <summary>Everything: the habit's owner.</summary>
    Owner,
}
