using TeamPulse.Insight.Application.TeamAnalytics.Models;

namespace TeamPulse.Insight.Application.Abstractions;

/// <summary>
/// Reads one team's buckets from <c>insight-team-daily</c> (data-model.md section 5, research R9). Throws
/// <see cref="AnalyticsStoreUnavailableException"/> when the store can't be read.
/// </summary>
public interface ITeamAnalyticsQueries
{
    /// <summary>The team's buckets from <paramref name="from"/> to <paramref name="to"/>, every type.</summary>
    /// <param name="teamId">The team.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored buckets; buckets with no item are absent.</returns>
    Task<IReadOnlyList<TeamBucket>> ListBucketsAsync(Guid teamId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}
