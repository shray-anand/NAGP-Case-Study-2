using System.Globalization;
using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Rules;

namespace TeamPulse.Notification.Store;

/// <summary>
/// The worker's copy of members' habits, <c>pk = HABITS</c>, <c>sk = HABIT#&lt;userId&gt;#&lt;habitId&gt;</c>
/// (data-model.md section 1, research R6). Each event is one <c>UpdateItem</c>, and the updates
/// commute: any order of <c>HabitCreated</c>, <c>HabitArchived</c> and <c>HabitCompleted</c> ends in
/// the same state, and a closed habit never becomes active again.
/// </summary>
public sealed class HabitRecords
{
    #region Constants and fields

    /// <summary>The partition every habit record is in.</summary>
    private const string Partition = "HABITS";

    /// <summary>How long a closed habit's tombstone is kept.</summary>
    private static readonly TimeSpan TombstoneLife = TimeSpan.FromDays(30);

    /// <summary>The attribute names (<c>status</c> is a reserved word).</summary>
    private static readonly Dictionary<string, string> Names = new() { ["#status"] = "status" };

    /// <summary>The store.</summary>
    private readonly DynamoStore<NotificationStoreMarker> _store;

    /// <summary>The clock for the tombstone's expiry.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Creates the records over the worker's store.</summary>
    /// <param name="store">The <c>notification-reminders</c> store.</param>
    /// <param name="time">The clock.</param>
    public HabitRecords(DynamoStore<NotificationStoreMarker> store, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(time);
        _store = store;
        _time = time;
    }

    #endregion

    #region Public methods

    /// <summary>Records a created habit: active, unless it was closed before.</summary>
    /// <param name="data">The event's data.</param>
    /// <param name="createdOn">The UTC date of the event's <c>occurredAt</c>.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public Task RecordCreatedAsync(HabitCreatedData data, DateOnly createdOn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        return UpdateAsync(
            data.UserId,
            data.HabitId,
            "SET userId = :user, habitId = :habit, activityType = :activity, createdOn = :created, #status = if_not_exists(#status, :active)",
            new Dictionary<string, AttributeValue>
            {
                [":user"] = StoreValues.S(NotificationIds.Id(data.UserId)),
                [":habit"] = StoreValues.S(NotificationIds.Id(data.HabitId)),
                [":activity"] = StoreValues.S(data.ActivityType),
                [":created"] = StoreValues.S(NotificationIds.Date(createdOn)),
                [":active"] = StoreValues.S("active"),
            },
            cancellationToken);
    }

    /// <summary>Records an archived or completed habit: inactive for good, kept as a tombstone for 30 days.</summary>
    /// <param name="data">The event's data.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>A task that completes when the record is written.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public Task RecordClosedAsync(HabitClosedData data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        return UpdateAsync(
            data.UserId,
            data.HabitId,
            "SET userId = :user, habitId = :habit, activityType = :activity, #status = :inactive, expiresAt = :expires",
            new Dictionary<string, AttributeValue>
            {
                [":user"] = StoreValues.S(NotificationIds.Id(data.UserId)),
                [":habit"] = StoreValues.S(NotificationIds.Id(data.HabitId)),
                [":activity"] = StoreValues.S(data.ActivityType),
                [":inactive"] = StoreValues.S("inactive"),
                [":expires"] = StoreValues.N((_time.GetUtcNow() + TombstoneLife).ToUnixTimeSeconds()),
            },
            cancellationToken);
    }

    /// <summary>A habit's activity type from its record, for a streak milestone (research R8).</summary>
    /// <param name="userId">The habit's owner.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The activity type, or null when the worker has no record of the habit.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be read in time.</exception>
    public async Task<string?> ActivityTypeOfAsync(Guid userId, Guid habitId, CancellationToken cancellationToken)
    {
        var response = await _store.ReadAsync(
            (client, cancel) => client.GetItemAsync(
                new GetItemRequest
                {
                    TableName = _store.TableName,
                    Key = StoreValues.Key(Partition, $"HABIT#{NotificationIds.Id(userId)}#{NotificationIds.Id(habitId)}"),
                    ConsistentRead = true,
                    ProjectionExpression = "activityType",
                },
                cancel),
            cancellationToken);
        return StoreValues.Text(response.Item, "activityType");
    }

    /// <summary>Every habit record, all pages, with a consistent read.</summary>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The records.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be read in time.</exception>
    public async Task<IReadOnlyList<HabitState>> ListAsync(CancellationToken cancellationToken)
    {
        var habits = new List<HabitState>();
        Dictionary<string, AttributeValue>? start = null;
        do
        {
            var page = await _store.ReadAsync(
                (client, cancel) => client.QueryAsync(
                    new QueryRequest
                    {
                        TableName = _store.TableName,
                        KeyConditionExpression = "pk = :pk",
                        ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":pk"] = StoreValues.S(Partition) },
                        ConsistentRead = true,
                        ExclusiveStartKey = start,
                    },
                    cancel),
                cancellationToken);
            foreach (var item in page.Items ?? [])
            {
                habits.Add(new HabitState(
                    Guid.Parse(StoreValues.Text(item, "userId")!),
                    Guid.Parse(StoreValues.Text(item, "habitId")!),
                    StoreValues.Text(item, "activityType")!,
                    StoreValues.Text(item, "createdOn") is { } created ? DateOnly.ParseExact(created, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
                    StoreValues.Text(item, "status") == "active"));
            }

            start = page.LastEvaluatedKey is { Count: > 0 } next ? next : null;
        }
        while (start is not null);

        return habits;
    }

    #endregion

    #region Private methods

    /// <summary>One habit record's update.</summary>
    private async Task UpdateAsync(
        Guid userId, Guid habitId, string update, Dictionary<string, AttributeValue> values, CancellationToken cancellationToken) =>
        await _store.WriteAsync(
            (client, cancel) => client.UpdateItemAsync(
                new UpdateItemRequest
                {
                    TableName = _store.TableName,
                    Key = StoreValues.Key(Partition, $"HABIT#{NotificationIds.Id(userId)}#{NotificationIds.Id(habitId)}"),
                    UpdateExpression = update,
                    ExpressionAttributeNames = Names,
                    ExpressionAttributeValues = values,
                },
                cancel),
            cancellationToken);

    #endregion
}
