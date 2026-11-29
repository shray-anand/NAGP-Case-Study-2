namespace TeamPulse.Tracking.Domain.Common;

/// <summary>The business rule a <see cref="DomainException"/> reports (specs/003-habits-activity-logging research R9, R10, R12).</summary>
public enum DomainRule
{
    /// <summary>A value doesn't satisfy its value object's rules. Request validation runs first, so this is a bug.</summary>
    InvalidValue,

    /// <summary>Only a habit's owner may log it (FR-014, US2-6).</summary>
    NotHabitOwner,

    /// <summary>A completed or archived habit's days can't be logged or changed (FR-006, US2-5).</summary>
    HabitNotActive,

    /// <summary>The day is outside the logging window (FR-015, research R12).</summary>
    OutsideLoggingWindow,
}
