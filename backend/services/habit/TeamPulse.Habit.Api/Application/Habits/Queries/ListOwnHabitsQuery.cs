namespace TeamPulse.Habits.Application.Habits.Queries;

/// <summary>List the caller's own habits: the raw query values, validated by <see cref="ListOwnHabitsHandler"/>.</summary>
/// <param name="Search">The raw <c>q</c>.</param>
/// <param name="ActivityType">The raw activity type filter.</param>
/// <param name="Statuses">The raw, repeatable status filter; active and completed when absent.</param>
/// <param name="Page">The raw <c>page</c>.</param>
/// <param name="PageSize">The raw <c>pageSize</c>.</param>
public sealed record ListOwnHabitsQuery(
    string? Search, string? ActivityType, IReadOnlyCollection<string?>? Statuses, string? Page, string? PageSize);
