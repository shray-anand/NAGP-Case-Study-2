using System.Globalization;
using Amazon.DynamoDBv2.Model;

namespace TeamPulse.Insight.Tests.Integration;

/// <summary>
/// Writes items as <c>analytics-aggregator</c> would, in their exact attribute formats (task T010,
/// data-model.md sections 1 to 5): <c>HabitRuns</c> with <c>runs</c> as <c>"&lt;start&gt;/&lt;end&gt;"</c>
/// strings, <c>MemberDay</c>, and <c>TeamBucket</c> with <c>contributors</c> as a string set. Every member
/// seed also writes a day status and a processed-event record that the reads must skip.
/// </summary>
public static class AnalyticsSeed
{
    #region Public methods

    /// <summary>Writes a <c>MemberDay</c> item (section 3), plus a day status in the same partition.</summary>
    /// <param name="factory">The factory whose member table to write.</param>
    /// <param name="userId">The member.</param>
    /// <param name="date">The day.</param>
    /// <param name="activityType">The type.</param>
    /// <param name="done">Done entries.</param>
    /// <param name="missed">Missed entries.</param>
    /// <param name="completed">Completed habits; 0 leaves the attribute out, as an item never completed has it.</param>
    /// <returns>A task that completes when the items are written.</returns>
    public static Task MemberDayAsync(InsightFactory factory, Guid userId, DateOnly date, string activityType, int done, int missed, int completed = 0)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = User(userId) },
            ["sk"] = new() { S = $"DAY#{Text(date)}#{activityType}" },
            ["date"] = new() { S = Text(date) },
            ["activityType"] = new() { S = activityType },
            ["done"] = Number(done),
            ["missed"] = Number(missed),
            ["expiresAt"] = Number(ExpiresAt(date)),
        };
        if (completed > 0)
        {
            item["completed"] = Number(completed);
        }

        var status = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = User(userId) },
            ["sk"] = new() { S = $"STATUS#{Id(Guid.NewGuid())}#{Text(date)}" },
            ["status"] = new() { S = "done" },
            ["changedAt"] = new() { S = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
            ["eventId"] = new() { S = Id(Guid.NewGuid()) },
            ["expiresAt"] = Number(ExpiresAt(date)),
        };
        return factory.Dynamo.PutItemsAsync(UserTable(factory), [item, status], TestContext.Current.CancellationToken);
    }

    /// <summary>Writes a <c>HabitRuns</c> item (section 1).</summary>
    /// <param name="factory">The factory whose member table to write.</param>
    /// <param name="userId">The member.</param>
    /// <param name="activityType">The habit's type, or null when only a <c>StreakUpdated</c> has arrived.</param>
    /// <param name="runs">The runs as <c>"&lt;start&gt;/&lt;end&gt;"</c>.</param>
    /// <param name="longestStreak">The reported longest streak, or null.</param>
    /// <returns>A task that completes when the item is written.</returns>
    public static Task HabitRunsAsync(InsightFactory factory, Guid userId, string? activityType, IEnumerable<string> runs, int? longestStreak = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var habitId = Id(Guid.NewGuid());
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = User(userId) },
            ["sk"] = new() { S = "RUNS#" + habitId },
            ["habitId"] = new() { S = habitId },
            ["runs"] = new() { L = runs.Select(r => new AttributeValue { S = r }).ToList(), IsLSet = true },
            ["version"] = Number(1),
            ["updatedAt"] = new() { S = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture) },
            ["expiresAt"] = Number(1_900_000_000),
        };
        if (activityType is not null)
        {
            item["activityType"] = new() { S = activityType };
        }

        if (longestStreak is { } longest)
        {
            item["longestStreak"] = Number(longest);
        }

        var processed = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "PROCESSED#analytics-aggregator#" + Id(Guid.NewGuid()) },
            ["sk"] = new() { S = "PROCESSED" },
        };
        return factory.Dynamo.PutItemsAsync(UserTable(factory), [item, processed], TestContext.Current.CancellationToken);
    }

    /// <summary>Writes a <c>TeamBucket</c> item (section 5). A bucket with no contributor isn't written: the aggregator never creates one.</summary>
    /// <param name="factory">The factory whose team table to write.</param>
    /// <param name="teamId">The team.</param>
    /// <param name="date">The day.</param>
    /// <param name="activityType">The type.</param>
    /// <param name="contributors">The contributing members.</param>
    /// <param name="done">Done entries.</param>
    /// <param name="missed">Missed entries.</param>
    /// <returns>A task that completes when the item is written.</returns>
    public static Task BucketAsync(InsightFactory factory, Guid teamId, DateOnly date, string activityType, IReadOnlyCollection<Guid> contributors, int done, int missed)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(contributors);
        if (contributors.Count == 0)
        {
            return Task.CompletedTask;
        }

        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "TEAM#" + Id(teamId) },
            ["sk"] = new() { S = $"DAY#{Text(date)}#{activityType}" },
            ["teamId"] = new() { S = Id(teamId) },
            ["date"] = new() { S = Text(date) },
            ["activityType"] = new() { S = activityType },
            ["done"] = Number(done),
            ["missed"] = Number(missed),
            ["contributors"] = new() { SS = contributors.Select(Id).ToList() },
            ["expiresAt"] = Number(ExpiresAt(date)),
        };
        return factory.Dynamo.PutItemsAsync(factory.TeamTable!, [item], TestContext.Current.CancellationToken);
    }

    #endregion

    #region Private methods

    /// <summary>The factory's member table.</summary>
    private static string UserTable(InsightFactory factory) => factory.UserTable ?? throw new InvalidOperationException("The tables aren't created yet.");

    /// <summary>A member's partition key.</summary>
    private static string User(Guid userId) => "USER#" + Id(userId);

    /// <summary>A UUID as text.</summary>
    private static string Id(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>A date as text.</summary>
    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Epoch seconds of <paramref name="date"/> + 400 days.</summary>
    private static long ExpiresAt(DateOnly date) => (date.DayNumber - DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber + 400) * 86_400L;

    /// <summary>A number attribute.</summary>
    private static AttributeValue Number(long value) => new() { N = value.ToString(CultureInfo.InvariantCulture) };

    #endregion
}
