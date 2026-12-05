namespace TeamPulse.Notification.Events;

/// <summary>
/// What <see cref="EventEnvelopeReader"/> made of a message body: an accepted
/// <see cref="EventMessage"/>, or the first problem found, which makes the message a never-retry
/// failure (research R3, R4). The detail type and correlation ID are kept when they were readable,
/// for the <c>event_rejected</c> log entry (data-model.md section 13).
/// </summary>
public sealed class ReadResult
{
    #region Constructors

    /// <summary>Creates a result.</summary>
    private ReadResult(EventMessage? message, string? problem, string? detailType, string? correlationId)
    {
        Message = message;
        Problem = problem;
        DetailType = detailType;
        CorrelationId = correlationId;
    }

    #endregion

    #region Properties

    /// <summary>The accepted message, or null when the body was rejected.</summary>
    public EventMessage? Message { get; }

    /// <summary>The check that failed and the JSON path, never a value; null when accepted.</summary>
    public string? Problem { get; }

    /// <summary>The detail type, when it was readable.</summary>
    public string? DetailType { get; }

    /// <summary>The correlation ID, when it was readable and well-formed.</summary>
    public string? CorrelationId { get; }

    #endregion

    #region Public methods

    /// <summary>An accepted message.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The result.</returns>
    public static ReadResult Accepted(EventMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new ReadResult(message, null, message.DetailType, message.CorrelationId);
    }

    /// <summary>A rejected body.</summary>
    /// <param name="problem">The check that failed and the JSON path, never a value.</param>
    /// <param name="detailType">The detail type, when readable.</param>
    /// <param name="correlationId">The correlation ID, when readable and well-formed.</param>
    /// <returns>The result.</returns>
    public static ReadResult Rejected(string problem, string? detailType = null, string? correlationId = null) =>
        new(null, problem, detailType, correlationId);

    #endregion
}
