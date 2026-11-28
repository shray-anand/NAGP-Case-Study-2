namespace TeamPulse.Tracking.Application.Entries.Queries;

/// <summary>List the caller's own entries: the raw query values, validated by <see cref="ListEntriesHandler"/>.</summary>
/// <param name="HabitId">The raw habit filter.</param>
/// <param name="ActivityType">The raw activity type filter.</param>
/// <param name="Status">The raw status filter.</param>
/// <param name="From">The raw first day.</param>
/// <param name="To">The raw last day.</param>
/// <param name="Page">The raw <c>page</c>.</param>
/// <param name="PageSize">The raw <c>pageSize</c>.</param>
public sealed record ListEntriesQuery(
    string? HabitId, string? ActivityType, string? Status, string? From, string? To, string? Page, string? PageSize);
