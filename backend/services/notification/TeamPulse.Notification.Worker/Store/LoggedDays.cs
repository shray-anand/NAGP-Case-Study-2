using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;

namespace TeamPulse.Notification.Store;

/// <summary>
/// That a habit has an entry, done or missed, for a day: <c>pk = LOGGED#&lt;date&gt;</c>,
/// <c>sk = HABIT#&lt;habitId&gt;</c> (data-model.md section 2, FR-012). Written whatever the habit
/// record says, so a log that arrives before its habit still counts.
/// </summary>
public sealed class LoggedDays
{
    #region Constants and fields

    /// <summary>The sort key prefix.</summary>
    private const string HabitPrefix = "HABIT#";

    /// <summary>The store.</summary>
    private readonly DynamoStore<NotificationStoreMarker> _store;

    #endregion

    #region Constructors

    /// <summary>Creates the logged days over the worker's store.</summary>
    /// <param name="store">The <c>notification-reminders</c> store.</param>
    public LoggedDays(DynamoStore<NotificationStoreMarker> store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    #endregion

    #region Public methods

    /// <summary>Records that the habit has an entry for its day; expires 8 days after the day (data-model.md section 2).</summary>
    /// <param name="data">The event's data.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>A task that completes when the item is written.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public async Task RecordAsync(ActivityLoggedData data, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        var item = StoreValues.Key(Partition(data.ActivityDate), HabitPrefix + NotificationIds.Id(data.HabitId));
        item["userId"] = StoreValues.S(NotificationIds.Id(data.UserId));
        item[StoreValues.ExpiresAt] = StoreValues.N(StoreValues.ExpiryAfter(data.ActivityDate, 8));
        await _store.WriteAsync(
            (client, cancel) => client.PutItemAsync(new PutItemRequest { TableName = _store.TableName, Item = item }, cancel),
            cancellationToken);
    }

    /// <summary>The habits with an entry for <paramref name="day"/>, all pages, with a consistent read.</summary>
    /// <param name="day">The day.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The habit identifiers.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be read in time.</exception>
    public async Task<IReadOnlySet<Guid>> HabitsLoggedOnAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var habits = new HashSet<Guid>();
        Dictionary<string, AttributeValue>? start = null;
        do
        {
            var page = await _store.ReadAsync(
                (client, cancel) => client.QueryAsync(
                    new QueryRequest
                    {
                        TableName = _store.TableName,
                        KeyConditionExpression = "pk = :pk",
                        ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":pk"] = StoreValues.S(Partition(day)) },
                        ProjectionExpression = "sk",
                        ConsistentRead = true,
                        ExclusiveStartKey = start,
                    },
                    cancel),
                cancellationToken);
            foreach (var item in page.Items ?? [])
            {
                habits.Add(Guid.Parse(StoreValues.Text(item, StoreValues.SortKey)![HabitPrefix.Length..]));
            }

            start = page.LastEvaluatedKey is { Count: > 0 } next ? next : null;
        }
        while (start is not null);

        return habits;
    }

    #endregion

    #region Private methods

    /// <summary>The partition of a day.</summary>
    private static string Partition(DateOnly day) => "LOGGED#" + NotificationIds.Date(day);

    #endregion
}
