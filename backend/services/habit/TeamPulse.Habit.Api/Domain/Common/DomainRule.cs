namespace TeamPulse.Habits.Domain.Common;

/// <summary>The business rule a <see cref="DomainException"/> reports (specs/003-habits-activity-logging research R7).</summary>
public enum DomainRule
{
    /// <summary>A value doesn't satisfy its value object's rules. Request validation runs first, so this is a bug.</summary>
    InvalidValue,

    /// <summary>The status change or edit isn't allowed in the habit's current status (data-model.md section 1).</summary>
    InvalidTransition,

    /// <summary>A member can have at most 50 active habits (FR-008).</summary>
    ActiveHabitLimit,
}
