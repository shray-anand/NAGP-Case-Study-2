namespace TeamPulse.Tracking.Application.Streaks.Queries;

/// <summary>List the caller's streaks: the raw query values, validated by <see cref="ListStreaksHandler"/>.</summary>
/// <param name="Today">The raw <c>today</c>: the member's calendar day.</param>
/// <param name="Page">The raw <c>page</c>.</param>
/// <param name="PageSize">The raw <c>pageSize</c>.</param>
public sealed record ListStreaksQuery(string? Today, string? Page, string? PageSize);
