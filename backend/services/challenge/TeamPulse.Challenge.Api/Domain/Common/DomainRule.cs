namespace TeamPulse.Challenges.Domain.Common;

/// <summary>The business rule a <see cref="DomainException"/> reports (data-model.md sections 1 and 2, research R2 and R3).</summary>
public enum DomainRule
{
    /// <summary>A value doesn't satisfy its value object's rules. Request validation runs first, so this is a bug.</summary>
    InvalidValue,

    /// <summary>A challenge can't start before the administrator's <c>today</c> (FR-002).</summary>
    StartsInPast,

    /// <summary>A challenge ends on or after its start date (FR-002).</summary>
    EndsBeforeStart,

    /// <summary>A challenge lasts at most 90 days, counting both ends (FR-002).</summary>
    TooLong,

    /// <summary>The target is from 1 to the challenge's number of days (FR-002).</summary>
    TargetOutOfRange,

    /// <summary>A challenge somebody has joined can't be deleted (FR-003, clarification Q4).</summary>
    HasParticipants,

    /// <summary>After the last day to join, the target can no longer be reached (FR-005, clarification Q3).</summary>
    JoinClosed,
}
