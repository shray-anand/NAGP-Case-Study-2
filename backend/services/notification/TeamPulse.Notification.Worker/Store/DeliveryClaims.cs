using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;

namespace TeamPulse.Notification.Store;

/// <summary>
/// The delivery claim of one exact notification, <c>pk = DELIVERY#&lt;notificationId&gt;</c>,
/// <c>sk = DELIVERY</c> (data-model.md section 4, research R7, D29): claim, confirm and release.
/// Together they make a notification written once however often its event arrives, except after a
/// crash between writing and confirming, when one identical entry may be written again.
/// </summary>
public sealed class DeliveryClaims
{
    #region Constants and fields

    /// <summary>The claim's sort key.</summary>
    private const string SortKey = "DELIVERY";

    /// <summary>The attribute names every expression uses (<c>state</c> is a reserved word).</summary>
    private static readonly Dictionary<string, string> Names = new()
    {
        ["#state"] = "state",
        ["#token"] = "claimToken",
        ["#lease"] = "leaseUntil",
    };

    /// <summary>The store.</summary>
    private readonly DynamoStore<NotificationStoreMarker> _store;

    /// <summary>The clock for leases and times.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Creates the claims over the worker's store.</summary>
    /// <param name="store">The <c>notification-reminders</c> store.</param>
    /// <param name="time">The clock.</param>
    public DeliveryClaims(DynamoStore<NotificationStoreMarker> store, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _time = time;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Claims a notification: succeeds when no claim exists, the pending one's lease ran out, or the
    /// pending one is this call's own (a write that landed after the store's timeout, retried with the
    /// same token by <see cref="ClaimWrites"/>). A reminder's claim expires 10 days after its day;
    /// other claims are kept.
    /// </summary>
    /// <param name="notificationId">The notification's identity.</param>
    /// <param name="reminderDay">The reminder's day, or null for any other kind.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>Claimed with a token, already delivered, or held by another copy.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public async Task<ClaimAttempt> ClaimAsync(string notificationId, DateOnly? reminderDay, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(notificationId);
        var now = _time.GetUtcNow();
        var token = Guid.NewGuid().ToString("D");
        var values = new Dictionary<string, AttributeValue>
        {
            [":pending"] = StoreValues.S("pending"),
            [":token"] = StoreValues.S(token),
            [":lease"] = StoreValues.S(StoreValues.Time(now + StoreValues.Lease)),
            [":now"] = StoreValues.S(StoreValues.Time(now)),
        };
        var update = "SET #state = :pending, #token = :token, #lease = :lease, claimedAt = :now";
        if (reminderDay is { } day)
        {
            values[":expires"] = StoreValues.N(StoreValues.ExpiryAfter(day, 10));
            update += ", expiresAt = :expires";
        }

        return await ClaimWrites.RetryAsync(async _ =>
        {
            try
            {
                await _store.WriteAsync(
                    (client, cancel) => client.UpdateItemAsync(
                        new UpdateItemRequest
                        {
                            TableName = _store.TableName,
                            Key = Key(notificationId),
                            UpdateExpression = update,
                            ConditionExpression = "attribute_not_exists(pk) OR (#state = :pending AND (#lease < :now OR #token = :token))",
                            ExpressionAttributeNames = Names,
                            ExpressionAttributeValues = values,
                            ReturnValuesOnConditionCheckFailure = ReturnValuesOnConditionCheckFailure.ALL_OLD,
                        },
                        cancel),
                    cancellationToken);
                return new ClaimAttempt(ClaimStatus.Claimed, token);
            }
            catch (ConditionalCheckFailedException failed)
            {
                var old = failed.Item is { Count: > 0 } item ? item : await ReadAsync(notificationId, cancellationToken);
                return StoreValues.Text(old, "state") == "delivered"
                    ? new ClaimAttempt(ClaimStatus.AlreadyDelivered, null)
                    : new ClaimAttempt(ClaimStatus.Held, null);
            }
        });
    }

    /// <summary>
    /// Marks the claim delivered, if this copy still holds it. A confirm the store didn't answer in
    /// time is retried; a retry that finds the claim delivered with no token left counts as confirmed,
    /// because the earlier attempt landed.
    /// </summary>
    /// <param name="notificationId">The notification's identity.</param>
    /// <param name="token">The token <see cref="ClaimAsync"/> returned.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>False when another copy took the claim over (<c>delivery_claim_lost</c>).</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public async Task<bool> ConfirmAsync(string notificationId, string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(notificationId);
        ArgumentException.ThrowIfNullOrEmpty(token);
        return await ClaimWrites.RetryAsync(async attempt =>
        {
            try
            {
                await _store.WriteAsync(
                    (client, cancel) => client.UpdateItemAsync(
                        new UpdateItemRequest
                        {
                            TableName = _store.TableName,
                            Key = Key(notificationId),
                            UpdateExpression = "SET #state = :delivered, deliveredAt = :now REMOVE #token, #lease",
                            ConditionExpression = "#token = :token",
                            ExpressionAttributeNames = Names,
                            ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                            {
                                [":delivered"] = StoreValues.S("delivered"),
                                [":now"] = StoreValues.S(StoreValues.Time(_time.GetUtcNow())),
                                [":token"] = StoreValues.S(token),
                            },
                        },
                        cancel),
                    cancellationToken);
                return true;
            }
            catch (ConditionalCheckFailedException) when (attempt > 1)
            {
                // An earlier attempt may have landed: then the claim is delivered with no token left.
                var item = await ReadAsync(notificationId, cancellationToken);
                return StoreValues.Text(item, "state") == "delivered" && StoreValues.Text(item, "claimToken") is null;
            }
            catch (ConditionalCheckFailedException)
            {
                return false;
            }
        });
    }

    /// <summary>Deletes the claim after a sink failure, if this copy still holds it, so a retry can deliver.</summary>
    /// <param name="notificationId">The notification's identity.</param>
    /// <param name="token">The token <see cref="ClaimAsync"/> returned.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>A task that completes when the claim is released or found taken over.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public async Task ReleaseAsync(string notificationId, string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(notificationId);
        ArgumentException.ThrowIfNullOrEmpty(token);
        await ClaimWrites.RetryAsync(async _ =>
        {
            try
            {
                await _store.WriteAsync(
                    (client, cancel) => client.DeleteItemAsync(
                        new DeleteItemRequest
                        {
                            TableName = _store.TableName,
                            Key = Key(notificationId),
                            ConditionExpression = "#token = :token",
                            ExpressionAttributeNames = new Dictionary<string, string> { ["#token"] = "claimToken" },
                            ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":token"] = StoreValues.S(token) },
                        },
                        cancel),
                    cancellationToken);
            }
            catch (ConditionalCheckFailedException)
            {
                // Another copy took the claim over after the lease, or an earlier attempt's delete
                // landed: either way nothing is left for this copy to release.
            }

            return true;
        });
    }

    /// <summary>Reads a claim with a consistent read, or null when there is none.</summary>
    /// <param name="notificationId">The notification's identity.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The item's attributes, or null.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be read in time.</exception>
    public async Task<IReadOnlyDictionary<string, AttributeValue>?> ReadAsync(string notificationId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(notificationId);
        var response = await _store.ReadAsync(
            (client, cancel) => client.GetItemAsync(
                new GetItemRequest { TableName = _store.TableName, Key = Key(notificationId), ConsistentRead = true },
                cancel),
            cancellationToken);
        return response.Item is { Count: > 0 } item ? item : null;
    }

    #endregion

    #region Private methods

    /// <summary>The claim's key.</summary>
    private static Dictionary<string, AttributeValue> Key(string notificationId) =>
        StoreValues.Key($"DELIVERY#{notificationId}", SortKey);

    #endregion
}
