namespace TeamPulse.Challenges.Domain.Common;

/// <summary>An aggregate refused a change that would break one of its rules (system design section 3.1).</summary>
public sealed class DomainException : Exception
{
    #region Constructors

    /// <summary>Creates an exception for an unspecified rule.</summary>
    public DomainException()
    {
    }

    /// <summary>Creates an exception for an unspecified rule.</summary>
    /// <param name="message">Describes the refused change.</param>
    public DomainException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception for an unspecified rule, caused by another exception.</summary>
    /// <param name="message">Describes the refused change.</param>
    /// <param name="innerException">The cause.</param>
    public DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception for a specific rule.</summary>
    /// <param name="rule">The rule the change would break.</param>
    /// <param name="message">Describes the refused change. Never contains a challenge's name or description.</param>
    public DomainException(DomainRule rule, string message)
        : base(message)
    {
        Rule = rule;
    }

    #endregion

    #region Properties

    /// <summary>The rule the change would break, when known.</summary>
    public DomainRule? Rule { get; }

    #endregion
}
