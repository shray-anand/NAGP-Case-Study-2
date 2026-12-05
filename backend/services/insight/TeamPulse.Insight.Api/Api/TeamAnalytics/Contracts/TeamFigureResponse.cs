using TeamPulse.Insight.Application.TeamAnalytics.Models;

namespace TeamPulse.Insight.Api.TeamAnalytics.Contracts;

/// <summary>
/// A team figure (<c>TeamFigure</c> in insight.yaml): <c>ShownFigure</c> with every count, or
/// <c>WithheldFigure</c> with every count <c>null</c>. Both shapes write every property.
/// </summary>
/// <param name="Withheld">Whether the figure is withheld.</param>
/// <param name="Contributors">Distinct contributors, or null when withheld.</param>
/// <param name="Done">Entries marked done, or null when withheld.</param>
/// <param name="Missed">Entries marked missed, or null when withheld.</param>
/// <param name="CompletionRate">The completion rate, or null when withheld.</param>
public sealed record TeamFigureResponse(bool Withheld, int? Contributors, int? Done, int? Missed, int? CompletionRate)
{
    #region Public methods

    /// <summary>Maps the policy's figure.</summary>
    /// <param name="figure">The figure.</param>
    /// <returns>The response.</returns>
    public static TeamFigureResponse From(TeamFigureModel figure)
    {
        ArgumentNullException.ThrowIfNull(figure);
        return new TeamFigureResponse(figure.Withheld, figure.Contributors, figure.Done, figure.Missed, figure.CompletionRate);
    }

    #endregion
}
