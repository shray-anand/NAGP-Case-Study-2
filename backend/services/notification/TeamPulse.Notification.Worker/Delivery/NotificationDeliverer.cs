using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Delivery;

/// <summary>
/// Delivers one exact notification (<c>reminder</c>, <c>badge-awarded</c>, <c>challenge-joined</c>)
/// once (FR-009, research R7, D29): claim, write through the sink, confirm. A milestone
/// (<c>streak-milestone</c>, <c>team-milestone</c>) is claimed once on its milestone record and may
/// fan out to several entries (research R8). A sink failure releases the claim so the retry
/// delivers; a live claim held by another copy is a retryable failure.
/// </summary>
public sealed class NotificationDeliverer
{
    #region Constants and fields

    /// <summary>The claims.</summary>
    private readonly DeliveryClaims _claims;

    /// <summary>The milestone records.</summary>
    private readonly MilestoneRecords _milestones;

    /// <summary>Where entries are written.</summary>
    private readonly INotificationSink _sink;

    /// <summary>The worker's operational logger.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the deliverer.</summary>
    /// <param name="claims">The delivery claims.</param>
    /// <param name="milestones">The milestone records.</param>
    /// <param name="sink">The notification sink.</param>
    /// <param name="loggerFactory">Creates the <see cref="NotificationLog.Category"/> logger.</param>
    public NotificationDeliverer(DeliveryClaims claims, MilestoneRecords milestones, INotificationSink sink, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(milestones);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _claims = claims;
        _milestones = milestones;
        _sink = sink;
        _logger = loggerFactory.CreateLogger(NotificationLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Delivers <paramref name="entry"/> unless it was delivered before.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>Whether this call wrote the entry.</returns>
    /// <exception cref="RetryableFailure">Another copy holds a live claim (<c>claim_held</c>).</exception>
    /// <exception cref="SinkFailedException">The sink failed; the claim was released.</exception>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be reached in time.</exception>
    public async Task<DeliveryResult> DeliverAsync(NotificationEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        DateOnly? reminderDay = entry.Kind == NotificationKind.Reminder ? entry.About : null;
        var claim = await _claims.ClaimAsync(entry.NotificationId, reminderDay, cancellationToken);
        switch (claim.Status)
        {
            case ClaimStatus.AlreadyDelivered:
                return DeliveryResult.AlreadyDelivered;
            case ClaimStatus.Held:
                throw new RetryableFailure(RetryableFailure.ClaimHeld);
        }

        var token = claim.Token!;
        try
        {
            await _sink.WriteAsync(entry, cancellationToken);
        }
        catch (SinkFailedException)
        {
            await _claims.ReleaseAsync(entry.NotificationId, token, CancellationToken.None);
            throw;
        }

        if (await _claims.ConfirmAsync(entry.NotificationId, token, cancellationToken))
        {
            NotificationLog.NotificationDelivered(_logger, entry.NotificationId, entry.Kind, entry.EventId, entry.CorrelationId);
        }
        else
        {
            NotificationLog.DeliveryClaimLost(_logger, entry.NotificationId, entry.Kind);
        }

        return DeliveryResult.Delivered;
    }

    /// <summary>
    /// Announces <paramref name="milestone"/> on the record <paramref name="key"/> unless it, or a
    /// higher one, was announced before: one claim, then every entry <paramref name="entries"/>
    /// builds (read after the claim, so a team's participants are current), then one confirm.
    /// </summary>
    /// <param name="key">The milestone record's partition key.</param>
    /// <param name="milestone">The milestone reached.</param>
    /// <param name="entries">Builds the entries to write once the milestone is claimed; may be empty.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>Whether this call announced the milestone.</returns>
    /// <exception cref="RetryableFailure">Another copy holds a live claim (<c>claim_held</c>).</exception>
    /// <exception cref="SinkFailedException">The sink failed; the claim was released.</exception>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be reached in time.</exception>
    public async Task<DeliveryResult> DeliverMilestoneAsync(
        string key, int milestone, Func<CancellationToken, Task<IReadOnlyList<NotificationEntry>>> entries, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(entries);
        var claim = await _milestones.ClaimAsync(key, milestone, cancellationToken);
        switch (claim.Status)
        {
            case ClaimStatus.AlreadyDelivered:
                return DeliveryResult.AlreadyDelivered;
            case ClaimStatus.Held:
                throw new RetryableFailure(RetryableFailure.ClaimHeld);
        }

        var token = claim.Token!;
        IReadOnlyList<NotificationEntry> written;
        try
        {
            written = await entries(cancellationToken);
            foreach (var entry in written)
            {
                await _sink.WriteAsync(entry, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is SinkFailedException or DynamoStoreUnavailableException)
        {
            await _milestones.ReleaseAsync(key, token, CancellationToken.None);
            throw;
        }

        var confirmed = await _milestones.ConfirmAsync(key, token, cancellationToken);
        foreach (var entry in written)
        {
            if (confirmed)
            {
                NotificationLog.NotificationDelivered(_logger, entry.NotificationId, entry.Kind, entry.EventId, entry.CorrelationId);
            }
            else
            {
                NotificationLog.DeliveryClaimLost(_logger, entry.NotificationId, entry.Kind);
            }
        }

        return DeliveryResult.Delivered;
    }

    #endregion
}
