namespace TeamPulse.Challenges.Application.Abstractions;

/// <summary>
/// The challenge was deleted between reading it and saving an enrollment for it: the enrollments'
/// foreign key refused the insert (research R2). The handler answers <c>404</c>, as for a challenge that
/// never existed.
/// </summary>
public sealed class MissingChallengeException : Exception
{
    #region Constructors

    /// <summary>Creates the exception.</summary>
    public MissingChallengeException()
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">Describes the failure.</param>
    public MissingChallengeException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception from the database error.</summary>
    /// <param name="message">Describes the failure.</param>
    /// <param name="innerException">The database error.</param>
    public MissingChallengeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    #endregion
}
