namespace TeamPulse.Tracking.Domain.Common;

/// <summary>The business rule a <see cref="DomainException"/> reports (specs/003-habits-activity-logging research R9).</summary>
public enum DomainRule
{
    /// <summary>A value doesn't satisfy its value object's rules. Request validation runs first, so this is a bug.</summary>
    InvalidValue,
}
