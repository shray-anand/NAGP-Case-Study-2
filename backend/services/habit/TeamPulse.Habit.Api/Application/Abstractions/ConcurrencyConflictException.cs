namespace TeamPulse.Habits.Application.Abstractions;

/// <summary>
/// A save lost a race: another request changed the same habit after it was loaded (the row's
/// <c>xmin</c> moved, research R7). Thrown by <see cref="IHabitUnitOfWork.SaveAsync"/>; handlers
/// answer <c>409</c>.
/// </summary>
public sealed class ConcurrencyConflictException : Exception
{
    #region Constants and fields

    /// <summary>The <c>409</c> detail.</summary>
    public const string Detail = "This habit changed. Reload and try again.";

    #endregion

    #region Constructors

    /// <summary>Creates the exception.</summary>
    public ConcurrencyConflictException()
        : base(Detail)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">Describes the conflict, without any habit's name.</param>
    public ConcurrencyConflictException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception from the database error.</summary>
    /// <param name="message">Describes the conflict, without any habit's name.</param>
    /// <param name="innerException">The database error.</param>
    public ConcurrencyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    #endregion
}
