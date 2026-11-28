namespace TeamPulse.Habits.Application.Habits.Queries;

/// <summary>List the team's shared habits: the raw query values, validated by <see cref="ListTeamHabitsHandler"/>.</summary>
/// <param name="Search">The raw <c>q</c>.</param>
/// <param name="ActivityType">The raw activity type filter.</param>
/// <param name="Page">The raw <c>page</c>.</param>
/// <param name="PageSize">The raw <c>pageSize</c>.</param>
public sealed record ListTeamHabitsQuery(string? Search, string? ActivityType, string? Page, string? PageSize);
