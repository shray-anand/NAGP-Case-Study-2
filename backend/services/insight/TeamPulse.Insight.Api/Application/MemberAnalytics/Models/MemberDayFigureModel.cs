namespace TeamPulse.Insight.Application.MemberAnalytics.Models;

/// <summary>A member's figure for one day (data-model.md section 9 <c>MemberDayFigure</c>).</summary>
/// <param name="Date">The day.</param>
/// <param name="Figure">The day's figure over the selected types.</param>
public sealed record MemberDayFigureModel(DateOnly Date, MemberFigureModel Figure);
