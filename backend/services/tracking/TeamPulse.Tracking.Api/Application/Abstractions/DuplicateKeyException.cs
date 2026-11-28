namespace TeamPulse.Tracking.Application.Abstractions;

/// <summary>
/// A save broke the one-entry-per-habit-per-day rule: a concurrent first log of the same day won
/// (research R9). Thrown by <see cref="ITrackingUnitOfWork.SaveAsync"/>; the handler retries once.
/// </summary>
public sealed class DuplicateKeyException : Exception
{
    #region Constructors

    /// <summary>Creates the exception.</summary>
    public DuplicateKeyException()
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">Describes the duplicate, without its values.</param>
    public DuplicateKeyException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception from the database error.</summary>
    /// <param name="message">Describes the duplicate, without its values.</param>
    /// <param name="innerException">The database error.</param>
    public DuplicateKeyException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    #endregion
}
