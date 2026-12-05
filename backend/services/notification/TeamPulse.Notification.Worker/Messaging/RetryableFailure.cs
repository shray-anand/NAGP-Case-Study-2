namespace TeamPulse.Notification.Messaging;

/// <summary>
/// Handling failed in a way a later receive may fix (research R3): the message stays on the queue,
/// its visibility is set by <see cref="RetryBackoff"/>, and redrive moves it to the dead-letter
/// queue after 5 receives. <see cref="ErrorKind"/> is the <c>errorKind</c> of
/// <c>event_processing_failed</c> (data-model.md section 13).
/// </summary>
public sealed class RetryableFailure : Exception
{
    #region Constants and fields

    /// <summary>The store couldn't be read or written in time.</summary>
    public const string StoreUnavailable = "store_unavailable";

    /// <summary>The sink couldn't write an entry.</summary>
    public const string SinkFailed = "sink_failed";

    /// <summary>Another copy holds a live delivery claim (research R7).</summary>
    public const string ClaimHeld = "claim_held";

    /// <summary>Any other error.</summary>
    public const string Unexpected = "unexpected";

    #endregion

    #region Constructors

    /// <summary>Creates an <see cref="Unexpected"/> failure.</summary>
    public RetryableFailure()
        : this(Unexpected)
    {
    }

    /// <summary>Creates the failure.</summary>
    /// <param name="errorKind">One of the kinds above.</param>
    public RetryableFailure(string errorKind)
        : this(errorKind, null)
    {
    }

    /// <summary>Creates the failure with its cause.</summary>
    /// <param name="errorKind">One of the kinds above.</param>
    /// <param name="innerException">The cause.</param>
    public RetryableFailure(string errorKind, Exception? innerException)
        : base($"Handling failed ({errorKind}); a retry may succeed.", innerException)
    {
        ErrorKind = errorKind;
    }

    #endregion

    #region Properties

    /// <summary>The failure's kind, as logged.</summary>
    public string ErrorKind { get; }

    #endregion
}
