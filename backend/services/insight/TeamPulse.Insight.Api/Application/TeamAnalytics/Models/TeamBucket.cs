namespace TeamPulse.Insight.Application.TeamAnalytics.Models;

/// <summary>
/// One stored team bucket (data-model.md section 5 <c>TeamBucket</c>): a team's figures for one day and
/// one activity type. Only <see cref="Privacy.TeamAggregatePolicy"/> reads <see cref="Contributors"/>, to
/// count them; no response ever carries them (research R7).
/// </summary>
/// <param name="Date">The day.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Done">Entries marked done, summed over the team's members.</param>
/// <param name="Missed">Entries marked missed, summed over the team's members.</param>
/// <param name="Contributors">The members with at least one entry of the type that day.</param>
public sealed record TeamBucket(DateOnly Date, string ActivityType, int Done, int Missed, IReadOnlySet<string> Contributors);
