using TeamPulse.Insight.Application.TeamAnalytics.Models;

namespace TeamPulse.Insight.Api.TeamAnalytics.Contracts;

/// <summary>A team figure for one day (<c>TeamDayFigure</c> in insight.yaml), shown or withheld.</summary>
/// <param name="Date">The day.</param>
/// <param name="Withheld">Whether the figure is withheld.</param>
/// <param name="Contributors">Distinct contributors, or null when withheld.</param>
/// <param name="Done">Entries marked done, or null when withheld.</param>
/// <param name="Missed">Entries marked missed, or null when withheld.</param>
/// <param name="CompletionRate">The completion rate, or null when withheld.</param>
public sealed record TeamDayFigureResponse(DateOnly Date, bool Withheld, int? Contributors, int? Done, int? Missed, int? CompletionRate)
{
    #region Public methods

    /// <summary>Maps the policy's day figure.</summary>
    /// <param name="day">The day figure.</param>
    /// <returns>The response.</returns>
    public static TeamDayFigureResponse From(TeamDayFigureModel day)
    {
        ArgumentNullException.ThrowIfNull(day);
        var figure = day.Figure;
        return new TeamDayFigureResponse(day.Date, figure.Withheld, figure.Contributors, figure.Done, figure.Missed, figure.CompletionRate);
    }

    #endregion
}
