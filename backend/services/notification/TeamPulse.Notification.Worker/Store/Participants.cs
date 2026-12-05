using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;

namespace TeamPulse.Notification.Store;

/// <summary>
/// That a member takes part in a challenge for a team, <c>pk = PARTICIPANTS#&lt;challengeId&gt;#&lt;teamId&gt;</c>,
/// <c>sk = USER#&lt;userId&gt;</c> (data-model.md section 3, FR-017). Used only to address a team's
/// milestones to its participants; the number of participants always comes from the event.
/// </summary>
public sealed class Participants
{
    #region Constants and fields

    /// <summary>The sort key prefix.</summary>
    private const string UserPrefix = "USER#";

    /// <summary>How long a participant outlives the challenge's last day (research R8).</summary>
    private const int DaysAfterEnd = 30;

    /// <summary>The store.</summary>
    private readonly DynamoStore<NotificationStoreMarker> _store;

    #endregion

    #region Constructors

    /// <summary>Creates the participants over the worker's store.</summary>
    /// <param name="store">The <c>notification-reminders</c> store.</param>
    public Participants(DynamoStore<NotificationStoreMarker> store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    #endregion

    #region Public methods

    /// <summary>Records the participant; expires 30 days after the challenge's last day (data-model.md section 3).</summary>
    /// <param name="data">The <c>ChallengeJoined</c> data.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>A task that completes when the item is written.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public async Task RecordAsync(ChallengeJoinedData data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        var item = StoreValues.Key(Partition(data.ChallengeId, data.TeamId), UserPrefix + NotificationIds.Id(data.UserId));
        item["joinedOn"] = StoreValues.S(NotificationIds.Date(data.JoinedOn));
        item[StoreValues.ExpiresAt] = StoreValues.N(StoreValues.ExpiryAfter(data.EndDate, DaysAfterEnd));
        await _store.WriteAsync(
            (client, cancel) => client.PutItemAsync(new PutItemRequest { TableName = _store.TableName, Item = item }, cancel),
            cancellationToken);
    }

    /// <summary>The team's recorded participants in the challenge, all pages, with a consistent read.</summary>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="teamId">The team.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The members, sorted by identifier.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be read in time.</exception>
    public async Task<IReadOnlyList<Guid>> ListAsync(Guid challengeId, Guid teamId, CancellationToken cancellationToken)
    {
        var members = new List<Guid>();
        Dictionary<string, AttributeValue>? start = null;
        do
        {
            var page = await _store.ReadAsync(
                (client, cancel) => client.QueryAsync(
                    new QueryRequest
                    {
                        TableName = _store.TableName,
                        KeyConditionExpression = "pk = :pk",
                        ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                        {
                            [":pk"] = StoreValues.S(Partition(challengeId, teamId)),
                        },
                        ProjectionExpression = "sk",
                        ConsistentRead = true,
                        ExclusiveStartKey = start,
                    },
                    cancel),
                cancellationToken);
            foreach (var item in page.Items ?? [])
            {
                members.Add(Guid.Parse(StoreValues.Text(item, StoreValues.SortKey)![UserPrefix.Length..]));
            }

            start = page.LastEvaluatedKey is { Count: > 0 } next ? next : null;
        }
        while (start is not null);

        return members;
    }

    #endregion

    #region Private methods

    /// <summary>The partition of a team in a challenge.</summary>
    private static string Partition(Guid challengeId, Guid teamId) =>
        $"PARTICIPANTS#{NotificationIds.Id(challengeId)}#{NotificationIds.Id(teamId)}";

    #endregion
}
