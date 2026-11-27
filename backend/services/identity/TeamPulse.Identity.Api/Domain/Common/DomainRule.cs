namespace TeamPulse.Identity.Domain.Common;

/// <summary>The business rule a <see cref="DomainException"/> reports.</summary>
public enum DomainRule
{
    /// <summary>A value doesn't satisfy its value object's rules. Request validation runs first, so this is a bug.</summary>
    InvalidValue,

    /// <summary>A manager must have a managed team (FR-020).</summary>
    ManagedTeamRequired,

    /// <summary>The platform must keep at least one active administrator (FR-023).</summary>
    LastAdministrator,
}
