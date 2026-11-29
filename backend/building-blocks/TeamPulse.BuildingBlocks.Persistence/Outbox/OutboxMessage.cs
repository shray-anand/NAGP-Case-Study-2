namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// One recorded event in a service's <c>outbox_messages</c> table (specs/003-habits-activity-logging
/// data-model.md section 3, D20). It is inserted in the same transaction as the change it announces
/// (FR-022), and only the publisher changes it afterwards: it leases the row, then sets
/// <see cref="PublishedAt"/>, or counts a failure and pushes <see cref="NextAttemptAt"/> back.
/// </summary>
public sealed class OutboxMessage
{
    #region Constants and fields

    /// <summary>The longest <see cref="DetailType"/>, matching EventBridge's limit.</summary>
    public const int DetailTypeMaxLength = 128;

    /// <summary>The longest <see cref="LastError"/>: an error code, never a message.</summary>
    public const int LastErrorMaxLength = 64;

    #endregion

    #region Constructors

    /// <summary>For EF Core materialisation only.</summary>
    private OutboxMessage()
    {
        DetailType = null!;
        Detail = null!;
    }

    /// <summary>Creates an unpublished message, due at once.</summary>
    private OutboxMessage(Guid id, string detailType, string detail, DateTimeOffset occurredAt)
    {
        Id = id;
        DetailType = detailType;
        Detail = detail;
        OccurredAt = occurredAt;
        NextAttemptAt = occurredAt;
    }

    #endregion

    #region Properties

    /// <summary>The envelope's <c>eventId</c>, a UUIDv7, so rows sort in recording order.</summary>
    public Guid Id { get; private set; }

    /// <summary>The EventBridge <c>DetailType</c>, for example <c>HabitCreated</c>.</summary>
    public string DetailType { get; private set; }

    /// <summary>The complete envelope JSON, sent verbatim as the <c>PutEvents</c> <c>Detail</c>. Never changes.</summary>
    public string Detail { get; private set; }

    /// <summary>The envelope's <c>occurredAt</c>; also the entry's EventBridge <c>Time</c>.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>When the bus accepted the entry; null while unpublished.</summary>
    public DateTimeOffset? PublishedAt { get; private set; }

    /// <summary>Failed publish attempts so far.</summary>
    public int Attempts { get; private set; }

    /// <summary>The earliest time the publisher tries again.</summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>The last <c>PutEvents</c> error code, or <c>call_failed</c>. Never a message or a payload.</summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// The publisher run that holds the row while it sends it, or null. Two publishers on one
    /// database never hold the same row (research R4, revised in R18).
    /// </summary>
    public Guid? LeaseId { get; private set; }

    /// <summary>
    /// When the lease ends. A publisher that dies while holding a row leaves the lease to run out,
    /// and the row is sent again by the next run, with the same envelope (FR-024).
    /// </summary>
    public DateTimeOffset? LeasedUntil { get; private set; }

    #endregion

    #region Public methods

    /// <summary>Creates a message for an envelope that has just been recorded.</summary>
    /// <param name="id">The envelope's <c>eventId</c>.</param>
    /// <param name="detailType">The EventBridge <c>DetailType</c>.</param>
    /// <param name="detail">The envelope JSON.</param>
    /// <param name="occurredAt">The envelope's <c>occurredAt</c>.</param>
    /// <returns>The unpublished message, due at <paramref name="occurredAt"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="detailType"/> or <paramref name="detail"/> is empty.</exception>
    public static OutboxMessage Create(Guid id, string detailType, string detail, DateTimeOffset occurredAt)
    {
        ArgumentException.ThrowIfNullOrEmpty(detailType);
        ArgumentException.ThrowIfNullOrEmpty(detail);
        return new OutboxMessage(id, detailType, detail, occurredAt);
    }

    /// <summary>
    /// The wait after <paramref name="attempts"/> failures: <c>2^attempts</c> seconds, capped at
    /// <paramref name="maxBackoff"/> (research R4).
    /// </summary>
    /// <param name="attempts">Failed attempts so far, including the latest; at least 1.</param>
    /// <param name="maxBackoff">The cap, from <c>Outbox__MaxBackoffMs</c>.</param>
    /// <returns>How long to wait before the next attempt.</returns>
    public static TimeSpan Backoff(int attempts, TimeSpan maxBackoff)
    {
        // 2^30 seconds already exceeds every allowed cap, so clamping keeps the power finite.
        var seconds = Math.Pow(2, Math.Clamp(attempts, 0, 30));
        return TimeSpan.FromSeconds(Math.Min(seconds, maxBackoff.TotalSeconds));
    }

    /// <summary>Records that the bus accepted the entry.</summary>
    /// <param name="now">The publisher's time.</param>
    public void MarkPublished(DateTimeOffset now)
    {
        PublishedAt = now;
        LastError = null;
        ReleaseLease();
    }

    /// <summary>Counts a failed attempt and schedules the next one with <see cref="Backoff"/>.</summary>
    /// <param name="errorCode">The <c>PutEvents</c> error code, or <c>call_failed</c>; truncated to 64 characters.</param>
    /// <param name="now">The publisher's time.</param>
    /// <param name="maxBackoff">The cap, from <c>Outbox__MaxBackoffMs</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="errorCode"/> is empty.</exception>
    public void MarkFailed(string errorCode, DateTimeOffset now, TimeSpan maxBackoff)
    {
        ArgumentException.ThrowIfNullOrEmpty(errorCode);
        Attempts++;
        NextAttemptAt = now + Backoff(Attempts, maxBackoff);
        LastError = errorCode.Length <= LastErrorMaxLength ? errorCode : errorCode[..LastErrorMaxLength];
        ReleaseLease();
    }

    #endregion

    #region Private methods

    /// <summary>Gives the row back once its outcome is recorded.</summary>
    private void ReleaseLease()
    {
        LeaseId = null;
        LeasedUntil = null;
    }

    #endregion
}
