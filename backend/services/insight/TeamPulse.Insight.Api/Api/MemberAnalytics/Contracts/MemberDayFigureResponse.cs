using TeamPulse.Insight.Application.MemberAnalytics.Models;

namespace TeamPulse.Insight.Api.MemberAnalytics.Contracts;

/// <summary>A member's figure for one day (<c>MemberDayFigure</c> in insight.yaml).</summary>
/// <param name="Date">The day.</param>
/// <param name="Done">Entries marked done.</param>
/// <param name="Missed">Entries marked missed.</param>
/// <param name="CompletionRate">The completion rate, or null with no entries.</param>
/// <param name="Completed">Habits marked completed.</param>
public sealed record MemberDayFigureResponse(DateOnly Date, int Done, int Missed, int? CompletionRate, int Completed)
{
    #region Public methods

    /// <summary>Maps the use case's day figure.</summary>
    /// <param name="day">The day figure.</param>
    /// <returns>The response.</returns>
    public static MemberDayFigureResponse From(MemberDayFigureModel day)
    {
        ArgumentNullException.ThrowIfNull(day);
        return new MemberDayFigureResponse(day.Date, day.Figure.Done, day.Figure.Missed, day.Figure.CompletionRate, day.Figure.Completed);
    }

    #endregion
}
