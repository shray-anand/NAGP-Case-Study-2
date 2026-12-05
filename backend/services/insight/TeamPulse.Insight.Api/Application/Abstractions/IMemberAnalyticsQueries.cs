using TeamPulse.Insight.Application.MemberAnalytics.Models;

namespace TeamPulse.Insight.Application.Abstractions;

/// <summary>
/// Reads one member's own items from <c>insight-user-daily</c> (data-model.md sections 1 and 3, research
/// R9). The key is the caller's <c>sub</c> only. Every method throws
/// <see cref="AnalyticsStoreUnavailableException"/> when the store can't be read.
/// </summary>
public interface IMemberAnalyticsQueries
{
    /// <summary>The member's day items from <paramref name="from"/> to <paramref name="to"/>, every type.</summary>
    /// <param name="userId">The caller's <c>sub</c>.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored days; days with no item are absent.</returns>
    Task<IReadOnlyList<MemberDayRecord>> ListDaysAsync(Guid userId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>The member's habit runs items.</summary>
    /// <param name="userId">The caller's <c>sub</c>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One record per habit the aggregator has seen.</returns>
    Task<IReadOnlyList<HabitRunsRecord>> ListHabitRunsAsync(Guid userId, CancellationToken cancellationToken);
}
