namespace TeamPulse.Insight.Application.MemberAnalytics.Models;

/// <summary>
/// One run of a habit (data-model.md section 1 <c>HabitRuns.runs</c>): consecutive done days, both ends
/// inclusive.
/// </summary>
/// <param name="Start">The run's first day.</param>
/// <param name="End">The run's last day.</param>
public sealed record HabitRun(DateOnly Start, DateOnly End);
