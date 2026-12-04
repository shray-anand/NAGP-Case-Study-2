namespace TeamPulse.Challenges.Application.Challenges.Queries;

/// <summary>List challenges: the raw query values, validated by <see cref="ListChallengesHandler"/>.</summary>
/// <param name="Today">The raw <c>today</c>: the caller's calendar day.</param>
/// <param name="Statuses">The raw, repeatable status filter; every status when absent.</param>
/// <param name="ActivityType">The raw activity type filter.</param>
/// <param name="From">The raw <c>from</c>.</param>
/// <param name="To">The raw <c>to</c>.</param>
/// <param name="Joined">The raw <c>joined</c>.</param>
/// <param name="Page">The raw <c>page</c>.</param>
/// <param name="PageSize">The raw <c>pageSize</c>.</param>
public sealed record ListChallengesQuery(
    string? Today,
    IReadOnlyCollection<string?>? Statuses,
    string? ActivityType,
    string? From,
    string? To,
    string? Joined,
    string? Page,
    string? PageSize);
