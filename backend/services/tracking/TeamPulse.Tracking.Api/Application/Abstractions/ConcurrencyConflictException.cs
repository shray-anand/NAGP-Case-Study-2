namespace TeamPulse.Tracking.Application.Abstractions;

/// <summary>
/// A save lost a race: another request changed the same entry after it was loaded (the row's
/// <c>xmin</c> moved, research R9). Thrown by <see cref="ITrackingUnitOfWork.SaveAsync"/>; the handler
/// retries once.
/// </summary>
public sealed class ConcurrencyConflictException : Exception
{
    #region Constructors

    /// <summary>Creates the exception.</summary>
    public ConcurrencyConflictException()
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">Describes the conflict.</param>
    public ConcurrencyConflictException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception from the database error.</summary>
    /// <param name="message">Describes the conflict.</param>
    /// <param name="innerException">The database error.</param>
    public ConcurrencyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    #endregion
}
