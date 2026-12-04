namespace TeamPulse.Challenges.Application.Abstractions;

/// <summary>
/// The member had already joined the challenge: a concurrent join committed first and the unique index
/// on <c>(challenge_id, user_id)</c> refused this one (research R2). The handler answers <c>200</c> with
/// the existing enrollment (FR-005).
/// </summary>
public sealed class DuplicateEnrollmentException : Exception
{
    #region Constructors

    /// <summary>Creates the exception.</summary>
    public DuplicateEnrollmentException()
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">Describes the conflict.</param>
    public DuplicateEnrollmentException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception from the database error.</summary>
    /// <param name="message">Describes the conflict.</param>
    /// <param name="innerException">The database error.</param>
    public DuplicateEnrollmentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    #endregion
}
