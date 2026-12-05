using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Insight.Application.Abstractions;
using TeamPulse.Insight.Application.TeamAnalytics.Models;

namespace TeamPulse.Insight.Infrastructure.Stores;

/// <summary>
/// Reads <c>insight-team-daily</c> (data-model.md section 5, research R9): one <c>BETWEEN</c> Query on
/// <c>TEAM#&lt;teamId&gt;</c>. The contributor sets go to the policy only, which counts them.
/// </summary>
public sealed class DynamoTeamAnalyticsQueries : ITeamAnalyticsQueries
{
    #region Constants and fields

    /// <summary>The team store: its client, table and timeout.</summary>
    private readonly DynamoStore<TeamDailyStore> _store;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="store">The team store, from the <c>TeamDaily__*</c> settings.</param>
    public DynamoTeamAnalyticsQueries(DynamoStore<TeamDailyStore> store)
    {
        _store = store;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<IReadOnlyList<TeamBucket>> ListBucketsAsync(Guid teamId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var (condition, low, high) = DynamoReads.DayRange(from, to);
        var items = await DynamoReads.QueryAllAsync(
            _store, "TEAM#" + DynamoReads.Id(teamId), condition, new Dictionary<string, string> { [":low"] = low, [":high"] = high }, cancellationToken);
        var buckets = new List<TeamBucket>();
        foreach (var item in items)
        {
            if (DynamoReads.Date(DynamoReads.String(item, "date")) is { } date && DynamoReads.String(item, "activityType") is { } type)
            {
                var contributors = item.TryGetValue("contributors", out var set) && set.SS is { } members
                    ? new HashSet<string>(members, StringComparer.Ordinal)
                    : new HashSet<string>(StringComparer.Ordinal);
                buckets.Add(new TeamBucket(date, type, DynamoReads.Number(item, "done"), DynamoReads.Number(item, "missed"), contributors));
            }
        }

        return buckets;
    }

    #endregion
}
