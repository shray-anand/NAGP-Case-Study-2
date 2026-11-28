namespace TeamPulse.Habits.Application;

/// <summary>What a caller may do with one habit (data-model.md section 1 "Access").</summary>
public enum HabitAccessLevel
{
    /// <summary>Nothing: the habit answers <c>404</c>, exactly like one that doesn't exist (FR-013).</summary>
    None,

    /// <summary>Read only: a teammate reading a shared active or completed habit. Writes answer <c>403</c>.</summary>
    Teammate,

    /// <summary>Everything: the habit's owner.</summary>
    Owner,
}
