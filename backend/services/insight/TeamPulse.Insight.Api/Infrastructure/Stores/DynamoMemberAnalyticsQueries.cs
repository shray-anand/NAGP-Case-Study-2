using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Insight.Application.Abstractions;
using TeamPulse.Insight.Application.MemberAnalytics.Models;

namespace TeamPulse.Insight.Infrastructure.Stores;

/// <summary>
/// Reads <c>insight-user-daily</c> (data-model.md sections 1 and 3, research R9). The partition is always
/// <c>USER#&lt;sub&gt;</c> of the caller: <c>MemberDay</c> items with one <c>BETWEEN</c> Query, and
/// <c>HabitRuns</c> items with <c>begins_with(sk, "RUNS#")</c>. Day statuses and processed-event records
/// share the table, and the key conditions keep them out of both reads.
/// </summary>
public sealed class DynamoMemberAnalyticsQueries : IMemberAnalyticsQueries
{
    #region Constants and fields

    /// <summary>The sort-key prefix of <c>HabitRuns</c> items.</summary>
    private const string RunsPrefix = "RUNS#";

    /// <summary>The member store: its client, table and timeout.</summary>
    private readonly DynamoStore<UserDailyStore> _store;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="store">The member store, from the <c>UserDaily__*</c> settings.</param>
    public DynamoMemberAnalyticsQueries(DynamoStore<UserDailyStore> store)
    {
        _store = store;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemberDayRecord>> ListDaysAsync(Guid userId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var (condition, low, high) = DynamoReads.DayRange(from, to);
        var items = await DynamoReads.QueryAllAsync(
            _store, Partition(userId), condition, new Dictionary<string, string> { [":low"] = low, [":high"] = high }, cancellationToken);
        var days = new List<MemberDayRecord>();
        foreach (var item in items)
        {
            if (DynamoReads.Date(DynamoReads.String(item, "date")) is { } date && DynamoReads.String(item, "activityType") is { } type)
            {
                days.Add(new MemberDayRecord(
                    date, type, DynamoReads.Number(item, "done"), DynamoReads.Number(item, "missed"), DynamoReads.Number(item, "completed")));
            }
        }

        return days;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<HabitRunsRecord>> ListHabitRunsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var items = await DynamoReads.QueryAllAsync(
            _store, Partition(userId), "pk = :pk AND begins_with(sk, :prefix)", new Dictionary<string, string> { [":prefix"] = RunsPrefix }, cancellationToken);
        return items.Select(item => new HabitRunsRecord(DynamoReads.String(item, "activityType"), Runs(item), LongestStreak(item))).ToList();
    }

    #endregion

    #region Private methods

    /// <summary>The caller's partition.</summary>
    private static string Partition(Guid userId) => "USER#" + DynamoReads.Id(userId);

    /// <summary>The habit's runs, from <c>"&lt;start&gt;/&lt;end&gt;"</c> strings; malformed ones are skipped.</summary>
    private static List<HabitRun> Runs(Dictionary<string, AttributeValue> item)
    {
        var runs = new List<HabitRun>();
        if (!item.TryGetValue("runs", out var list) || list.L is null)
        {
            return runs;
        }

        foreach (var value in list.L)
        {
            var parts = value.S?.Split('/');
            if (parts is { Length: 2 } && DynamoReads.Date(parts[0]) is { } start && DynamoReads.Date(parts[1]) is { } end && start <= end)
            {
                runs.Add(new HabitRun(start, end));
            }
        }

        return runs;
    }

    /// <summary>The habit's longest reported streak, or null when no <c>StreakUpdated</c> has arrived.</summary>
    private static int? LongestStreak(Dictionary<string, AttributeValue> item) =>
        item.ContainsKey("longestStreak") ? DynamoReads.Number(item, "longestStreak") : null;

    #endregion
}
