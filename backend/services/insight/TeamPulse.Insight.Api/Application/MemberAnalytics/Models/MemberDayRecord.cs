namespace TeamPulse.Insight.Application.MemberAnalytics.Models;

/// <summary>
/// One stored member day (data-model.md section 3 <c>MemberDay</c>): the caller's counts for one day and
/// one activity type, as <c>analytics-aggregator</c> wrote them. Absent attributes read as 0.
/// </summary>
/// <param name="Date">The day.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Done">Entries of the type marked done that day.</param>
/// <param name="Missed">Entries of the type marked missed that day.</param>
/// <param name="Completed">Habits of the type completed that day.</param>
public sealed record MemberDayRecord(DateOnly Date, string ActivityType, int Done, int Missed, int Completed);
