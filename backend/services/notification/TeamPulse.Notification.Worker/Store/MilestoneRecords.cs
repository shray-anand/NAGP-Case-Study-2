using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Notification.Delivery;

namespace TeamPulse.Notification.Store;

/// <summary>
/// The milestone record of one habit's streak, <c>pk = MILESTONE#streak#&lt;habitId&gt;</c>, or of
/// one team in one challenge, <c>pk = MILESTONE#team#&lt;challengeId&gt;#&lt;teamId&gt;</c>, with
/// <c>sk = MILESTONE</c> (data-model.md section 5, research R8). <c>highest</c> is the highest
/// milestone announced or being announced; every milestone at or below it counts as announced, so a
/// jump announces only its highest milestone and the skipped ones never come. Claim, confirm and
/// release work like the delivery claims (research R7), with <c>previous</c> keeping the
/// <c>highest</c> a release returns to.
/// </summary>
public sealed class MilestoneRecords
{
    #region Constants and fields

    /// <summary>The record's sort key.</summary>
    private const string SortKey = "MILESTONE";

    /// <summary>The attribute names the expressions use.</summary>
    private static readonly Dictionary<string, string> Names = new()
    {
        ["#highest"] = "highest",
        ["#pending"] = "pending",
        ["#token"] = "claimToken",
        ["#lease"] = "leaseUntil",
        ["#previous"] = "previous",
    };

    /// <summary>The store.</summary>
    private readonly DynamoStore<NotificationStoreMarker> _store;

    /// <summary>The clock for leases.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Creates the records over the worker's store.</summary>
    /// <param name="store">The <c>notification-reminders</c> store.</param>
    /// <param name="time">The clock.</param>
    public MilestoneRecords(DynamoStore<NotificationStoreMarker> store, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _time = time;
    }

    #endregion

    #region Public methods

    /// <summary>The record key of a habit's streak milestones.</summary>
    /// <param name="habitId">The habit.</param>
    /// <returns>The partition key.</returns>
    public static string StreakKey(Guid habitId) => $"MILESTONE#streak#{NotificationIds.Id(habitId)}";

    /// <summary>The record key of a team's milestones in a challenge.</summary>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="teamId">The team.</param>
    /// <returns>The partition key.</returns>
    public static string TeamKey(Guid challengeId, Guid teamId) =>
        $"MILESTONE#team#{NotificationIds.Id(challengeId)}#{NotificationIds.Id(teamId)}";

    /// <summary>
    /// Claims milestone <paramref name="milestone"/>: succeeds when nothing at or above it was
    /// announced, when a copy that was delivering exactly it let its lease run out, or when the
    /// pending claim is this call's own (a write that landed after the store's timeout, retried with
    /// the same token by <see cref="ClaimWrites"/>).
    /// </summary>
    /// <param name="key">The record's partition key (<see cref="StreakKey"/> or <see cref="TeamKey"/>).</param>
    /// <param name="milestone">The milestone reached.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>Claimed with a token; already announced or superseded; or held by a live claim.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public async Task<ClaimAttempt> ClaimAsync(string key, int milestone, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var now = _time.GetUtcNow();
        var token = Guid.NewGuid().ToString("D");
        return await ClaimWrites.RetryAsync(async _ =>
        {
            var claimed = await TryUpdateAsync(
                key,
                "SET #previous = if_not_exists(#highest, :none), #highest = :m, #pending = :m, #token = :token, #lease = :lease",
                "attribute_not_exists(#highest) OR #highest < :m",
                milestone,
                token,
                now,
                cancellationToken);
            if (claimed is null)
            {
                return new ClaimAttempt(ClaimStatus.Claimed, token);
            }

            // A copy claimed exactly this milestone: this call's own earlier attempt, whose write
            // landed after the timeout, or another copy, taken over once its lease has run out. Both
            // keep the previous highest it recorded for a release.
            if (!IsPending(claimed, milestone))
            {
                return new ClaimAttempt(ClaimStatus.AlreadyDelivered, null);
            }

            var retaken = await TryUpdateAsync(
                key,
                "SET #token = :token, #lease = :lease",
                "#pending = :m AND (#lease < :now OR #token = :token)",
                milestone,
                token,
                now,
                cancellationToken);
            if (retaken is null)
            {
                return new ClaimAttempt(ClaimStatus.Claimed, token);
            }

            return IsPending(retaken, milestone)
                ? new ClaimAttempt(ClaimStatus.Held, null)
                : new ClaimAttempt(ClaimStatus.AlreadyDelivered, null);
        });
    }

    /// <summary>Ends the delivery, if this copy still holds the claim: the milestone stays announced.</summary>
    /// <param name="key">The record's partition key.</param>
    /// <param name="token">The token <see cref="ClaimAsync"/> returned.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>False when another copy took the claim over (<c>delivery_claim_lost</c>).</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public Task<bool> ConfirmAsync(string key, string token, CancellationToken cancellationToken) =>
        EndAsync(key, token, "REMOVE #pending, #token, #lease, #previous", cancellationToken);

    /// <summary>
    /// Undoes the claim after a sink failure, if this copy still holds it: <c>highest</c> returns to
    /// what it was before (0 when there was none), so a retry can deliver the milestone.
    /// </summary>
    /// <param name="key">The record's partition key.</param>
    /// <param name="token">The token <see cref="ClaimAsync"/> returned.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>A task that completes when the claim is released or found taken over.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public Task ReleaseAsync(string key, string token, CancellationToken cancellationToken) =>
        EndAsync(key, token, "SET #highest = #previous REMOVE #pending, #token, #lease", cancellationToken);

    /// <summary>Reads a record with a consistent read, or null when there is none.</summary>
    /// <param name="key">The record's partition key.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The item's attributes, or null.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be read in time.</exception>
    public async Task<IReadOnlyDictionary<string, AttributeValue>?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var response = await _store.ReadAsync(
            (client, cancel) => client.GetItemAsync(
                new GetItemRequest { TableName = _store.TableName, Key = StoreValues.Key(key, SortKey), ConsistentRead = true },
                cancel),
            cancellationToken);
        return response.Item is { Count: > 0 } item ? item : null;
    }

    #endregion

    #region Private methods

    /// <summary>Whether <paramref name="old"/> is a delivery of exactly <paramref name="milestone"/> in progress.</summary>
    private static bool IsPending(IReadOnlyDictionary<string, AttributeValue> old, int milestone) =>
        StoreValues.Number(old, "pending") == milestone;

    /// <summary>
    /// A conditional claim update. Returns null on success, or the item as it was when the condition
    /// failed (read again when DynamoDB didn't return it; empty when it is gone).
    /// </summary>
    private async Task<IReadOnlyDictionary<string, AttributeValue>?> TryUpdateAsync(
        string key, string update, string condition, int milestone, string token, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            await _store.WriteAsync(
                (client, cancel) => client.UpdateItemAsync(
                    new UpdateItemRequest
                    {
                        TableName = _store.TableName,
                        Key = StoreValues.Key(key, SortKey),
                        UpdateExpression = update,
                        ConditionExpression = condition,
                        ExpressionAttributeNames = Used(Names, update + " " + condition),
                        ExpressionAttributeValues = Used(
                            new Dictionary<string, AttributeValue>
                            {
                                [":m"] = StoreValues.N(milestone),
                                [":none"] = StoreValues.N(0),
                                [":token"] = StoreValues.S(token),
                                [":lease"] = StoreValues.S(StoreValues.Time(now + StoreValues.Lease)),
                                [":now"] = StoreValues.S(StoreValues.Time(now)),
                            },
                            update + " " + condition),
                        ReturnValuesOnConditionCheckFailure = ReturnValuesOnConditionCheckFailure.ALL_OLD,
                    },
                    cancel),
                cancellationToken);
            return null;
        }
        catch (ConditionalCheckFailedException failed)
        {
            var old = failed.Item is { Count: > 0 } item ? item : await ReadAsync(key, cancellationToken);
            return old ?? new Dictionary<string, AttributeValue>();
        }
    }

    /// <summary>
    /// Confirms or releases, conditioned on the claim token, retrying a write the store didn't answer
    /// in time. A retry that finds no pending claim and no token left counts as done: the earlier
    /// attempt landed.
    /// </summary>
    private async Task<bool> EndAsync(string key, string token, string update, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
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
                            Key = StoreValues.Key(key, SortKey),
                            UpdateExpression = update,
                            ConditionExpression = "#token = :token",
                            ExpressionAttributeNames = Used(Names, update + " #token"),
                            ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":token"] = StoreValues.S(token) },
                        },
                        cancel),
                    cancellationToken);
                return true;
            }
            catch (ConditionalCheckFailedException) when (attempt > 1)
            {
                var item = await ReadAsync(key, cancellationToken);
                return item is not null && !item.ContainsKey("pending") && !item.ContainsKey("claimToken");
            }
            catch (ConditionalCheckFailedException)
            {
                // Another copy took the claim over after the lease: it is theirs to finish.
                return false;
            }
        });
    }

    /// <summary>Only the placeholders an expression uses: DynamoDB rejects unused ones.</summary>
    private static Dictionary<string, T> Used<T>(Dictionary<string, T> all, string expression) =>
        all.Where(p => expression.Contains(p.Key, StringComparison.Ordinal)).ToDictionary(p => p.Key, p => p.Value);

    #endregion
}
