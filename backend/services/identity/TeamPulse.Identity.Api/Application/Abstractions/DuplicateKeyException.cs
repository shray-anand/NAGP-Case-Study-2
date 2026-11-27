namespace TeamPulse.Identity.Application.Abstractions;

/// <summary>
/// A save broke a uniqueness rule, such as a second account with the same email address created at
/// the same moment. Thrown by <see cref="IIdentityUnitOfWork.SaveChangesAsync"/>.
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
