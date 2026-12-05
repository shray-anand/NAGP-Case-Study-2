namespace TeamPulse.Notification.Delivery;

/// <summary>
/// A sink couldn't write an entry (research R7, step 2): the deliverer releases the claim and the
/// message is retried (<c>errorKind</c> <c>sink_failed</c>, data-model.md section 13).
/// </summary>
public sealed class SinkFailedException : Exception
{
    #region Constructors

    /// <summary>Creates the exception.</summary>
    public SinkFailedException()
        : this("The notification entry couldn't be written.")
    {
    }

    /// <summary>Creates the exception with a message naming what failed, never the entry.</summary>
    /// <param name="message">What failed.</param>
    public SinkFailedException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with its cause.</summary>
    /// <param name="message">What failed.</param>
    /// <param name="innerException">The sink's error.</param>
    public SinkFailedException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    #endregion
}
