using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.Badges.Models;
using TeamPulse.Challenges.Application.Enrollments.Models;
using TeamPulse.Challenges.Domain.Leaderboards;

namespace TeamPulse.Challenges.Infrastructure.Progress;

/// <summary>
/// Reads <c>challenge-progress</c> (data-model.md sections 6 to 8, research R5). Member keys come only
/// from the caller's <c>sub</c>: <c>MemberProgress</c> at <c>USER#&lt;sub&gt;</c> /
/// <c>PROGRESS#&lt;challengeId&gt;</c> and <c>BadgeAward</c> items under <c>USER#&lt;sub&gt;</c> with
/// prefix <c>BADGE#</c>. Team standings are under <c>CHALLENGE#&lt;challengeId&gt;</c> with prefix
/// <c>TEAM#</c>. The member lock, day statuses and processed-event records share the table, and the key
/// and prefixes keep them out of every read. The store's timeout and failure classification come from
/// <see cref="DynamoStore{TMarker}"/> (D24); any store failure becomes
/// <see cref="ProgressStoreUnavailableException"/>.
/// </summary>
public sealed class DynamoProgressQueries : IProgressQueries
{
    #region Constants and fields

    /// <summary>The sort-key prefix of <c>MemberProgress</c> items.</summary>
    private const string ProgressPrefix = "PROGRESS#";

    /// <summary>The sort-key prefix of <c>TeamStanding</c> items.</summary>
    private const string TeamPrefix = "TEAM#";

    /// <summary>The sort-key prefix of <c>BadgeAward</c> items.</summary>
    private const string BadgePrefix = "BADGE#";

    /// <summary>The progress store: its client, table and timeout.</summary>
    private readonly DynamoStore<ProgressStore> _store;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="store">The progress store, from the <c>Progress__*</c> settings.</param>
    public DynamoProgressQueries(DynamoStore<ProgressStore> store)
    {
        _store = store;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProgressSnapshot?> GetProgressAsync(Guid userId, Guid challengeId, CancellationToken cancellationToken)
    {
        var request = new GetItemRequest
        {
            TableName = _store.TableName,
            Key = new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = "USER#" + Id(userId) },
                ["sk"] = new() { S = ProgressPrefix + Id(challengeId) },
            },
        };
        var response = await ReadAsync((dynamo, ct) => dynamo.GetItemAsync(request, ct), cancellationToken);
        return response.Item is { Count: > 0 } item
            ? new ProgressSnapshot(Number(item, "countedDays"), Math.Min(100, Number(item, "percentComplete")))
            : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StandingSnapshot>> ListStandingsAsync(Guid challengeId, CancellationToken cancellationToken)
    {
        var standings = new List<StandingSnapshot>();
        foreach (var item in await QueryAllAsync("CHALLENGE#" + Id(challengeId), TeamPrefix, cancellationToken))
        {
            if (item.TryGetValue("teamId", out var team) && Guid.TryParse(team.S, out var teamId))
            {
                standings.Add(new StandingSnapshot(
                    teamId, Number(item, "participants"), Number(item, "score"), Math.Min(100, Number(item, "percentComplete"))));
            }
        }

        return standings;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EarnedBadge>> ListBadgesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var badges = new List<EarnedBadge>();
        foreach (var item in await QueryAllAsync("USER#" + Id(userId), BadgePrefix, cancellationToken))
        {
            if (item.TryGetValue("badgeId", out var badge) && !string.IsNullOrEmpty(badge.S)
                && item.TryGetValue("awardedOn", out var awarded)
                && DateOnly.TryParseExact(awarded.S, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var awardedOn))
            {
                badges.Add(new EarnedBadge(badge.S, awardedOn));
            }
        }

        return badges;
    }

    #endregion

    #region Private methods

    /// <summary>A UUID as the store writes it.</summary>
    private static string Id(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>A non-negative number attribute, or 0 when missing or invalid.</summary>
    private static int Number(Dictionary<string, AttributeValue> item, string name) =>
        item.TryGetValue(name, out var value) && int.TryParse(value.N, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;

    /// <summary>Every item of <paramref name="partition"/> whose sort key starts with <paramref name="prefix"/>, across pages.</summary>
    private async Task<List<Dictionary<string, AttributeValue>>> QueryAllAsync(string partition, string prefix, CancellationToken cancellationToken)
    {
        var items = new List<Dictionary<string, AttributeValue>>();
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var request = new QueryRequest
            {
                TableName = _store.TableName,
                KeyConditionExpression = "pk = :pk AND begins_with(sk, :prefix)",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":pk"] = new() { S = partition },
                    [":prefix"] = new() { S = prefix },
                },
                ExclusiveStartKey = startKey,
            };
            var response = await ReadAsync((dynamo, ct) => dynamo.QueryAsync(request, ct), cancellationToken);
            items.AddRange(response.Items ?? []);
            startKey = response.LastEvaluatedKey is { Count: > 0 } next ? next : null;
        }
        while (startKey is not null);

        return items;
    }

    /// <summary>Runs one read with the <c>Progress__TimeoutMs</c> limit, turning store failures into <see cref="ProgressStoreUnavailableException"/>.</summary>
    private async Task<T> ReadAsync<T>(Func<IAmazonDynamoDB, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            return await _store.ReadAsync(read, cancellationToken);
        }
        catch (DynamoStoreUnavailableException ex)
        {
            throw new ProgressStoreUnavailableException(ex.Kind, ex.InnerException);
        }
    }

    #endregion
}
