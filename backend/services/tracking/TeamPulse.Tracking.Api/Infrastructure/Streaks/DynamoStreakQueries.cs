using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Microsoft.Extensions.Options;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Application.Streaks.Models;
using TeamPulse.Tracking.Domain.Streaks;

namespace TeamPulse.Tracking.Infrastructure.Streaks;

/// <summary>
/// Reads Streak items from <c>tracking-streaks</c> (specs/004-event-pipeline-streaks data-model.md
/// section 1, research R6 and R8). Keys come only from the caller's <c>sub</c>:
/// <c>Streak.pk = USER#&lt;sub&gt;</c> and <c>Streak.sk = STREAK#&lt;habitId&gt;</c>. Day statuses and
/// processed-event records share the table, and the <c>STREAK#</c> prefix keeps them out of every read.
/// Any store failure becomes <see cref="StreakStoreUnavailableException"/>.
/// </summary>
public sealed class DynamoStreakQueries : IStreakQueries
{
    #region Constants and fields

    /// <summary>The sort-key prefix of Streak items.</summary>
    private const string StreakPrefix = "STREAK#";

    /// <summary>The DynamoDB client.</summary>
    private readonly IAmazonDynamoDB _dynamo;

    /// <summary>The table and the timeout.</summary>
    private readonly StreaksOptions _options;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="dynamo">The DynamoDB client.</param>
    /// <param name="options">The <c>Streaks__*</c> settings.</param>
    public DynamoStreakQueries(IAmazonDynamoDB dynamo, IOptions<StreaksOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _dynamo = dynamo;
        _options = options.Value;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<StreakSnapshot?> GetAsync(Guid userId, Guid habitId, CancellationToken cancellationToken)
    {
        var request = new GetItemRequest
        {
            TableName = _options.TableName,
            Key = new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = Partition(userId) },
                ["sk"] = new() { S = StreakPrefix + habitId.ToString("D", CultureInfo.InvariantCulture) },
            },
        };
        var response = await ReadAsync((ct) => _dynamo.GetItemAsync(request, ct), cancellationToken);
        return response.Item is { Count: > 0 } item ? Snapshot(item) : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredStreak>> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var streaks = new List<StoredStreak>();
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var request = new QueryRequest
            {
                TableName = _options.TableName,
                KeyConditionExpression = "pk = :pk AND begins_with(sk, :prefix)",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":pk"] = new() { S = Partition(userId) },
                    [":prefix"] = new() { S = StreakPrefix },
                },
                ExclusiveStartKey = startKey,
            };
            var response = await ReadAsync((ct) => _dynamo.QueryAsync(request, ct), cancellationToken);
            foreach (var item in response.Items ?? [])
            {
                if (item.TryGetValue("habitId", out var habit) && Guid.TryParse(habit.S, out var habitId))
                {
                    streaks.Add(new StoredStreak(habitId, Snapshot(item)));
                }
            }

            startKey = response.LastEvaluatedKey is { Count: > 0 } next ? next : null;
        }
        while (startKey is not null);

        return streaks;
    }

    #endregion

    #region Private methods

    /// <summary><c>Streak.pk</c> for a member.</summary>
    private static string Partition(Guid userId) => "USER#" + userId.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>Maps <c>Streak.currentStreak</c>, <c>Streak.longestStreak</c> and <c>Streak.latestDoneDate</c>.</summary>
    private static StreakSnapshot Snapshot(Dictionary<string, AttributeValue> item) =>
        new(
            Number(item, "currentStreak"),
            Number(item, "longestStreak"),
            item.TryGetValue("latestDoneDate", out var latest)
                && DateOnly.TryParseExact(latest.S, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : null);

    /// <summary>A non-negative number attribute, or 0 when missing or invalid.</summary>
    private static int Number(Dictionary<string, AttributeValue> item, string name) =>
        item.TryGetValue(name, out var value) && int.TryParse(value.N, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;

    /// <summary>Runs one read with the <c>Streaks__TimeoutMs</c> limit, turning store failures into <see cref="StreakStoreUnavailableException"/>.</summary>
    private async Task<T> ReadAsync<T>(Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);
        try
        {
            return await read(timeout.Token);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new StreakStoreUnavailableException(StreakStoreUnavailableException.Timeout, ex);
        }
        catch (ResourceNotFoundException ex)
        {
            throw new StreakStoreUnavailableException(StreakStoreUnavailableException.MissingTable, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new StreakStoreUnavailableException(StreakStoreUnavailableException.Unreachable, ex);
        }
        catch (AmazonServiceException ex) when (ex.InnerException is HttpRequestException or System.Net.Sockets.SocketException)
        {
            throw new StreakStoreUnavailableException(StreakStoreUnavailableException.Unreachable, ex);
        }
        catch (AmazonServiceException ex)
        {
            // An error DynamoDB answered with: throttling, an internal error, access denied. It doesn't
            // derive from AmazonClientException, so it needs its own catch to become a 503.
            throw new StreakStoreUnavailableException(StreakStoreUnavailableException.Error, ex);
        }
        catch (AmazonClientException ex)
        {
            throw new StreakStoreUnavailableException(StreakStoreUnavailableException.Error, ex);
        }
    }

    #endregion
}
