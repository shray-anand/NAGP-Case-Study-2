namespace TeamPulse.Insight.Application.TeamAnalytics.Models;

/// <summary>
/// A team figure (data-model.md section 9 <c>TeamAggregatePolicy</c>): shown, with at least 3
/// contributors and every count, or withheld, with every count null. Only
/// <see cref="Privacy.TeamAggregatePolicy"/> builds one.
/// </summary>
/// <param name="Withheld">Whether the figure is withheld.</param>
/// <param name="Contributors">Distinct contributors, or null when withheld.</param>
/// <param name="Done">Entries marked done, or null when withheld.</param>
/// <param name="Missed">Entries marked missed, or null when withheld.</param>
/// <param name="CompletionRate">The completion rate, or null when withheld.</param>
public sealed record TeamFigureModel(bool Withheld, int? Contributors, int? Done, int? Missed, int? CompletionRate)
{
    #region Properties

    /// <summary>The withheld figure: no count at all.</summary>
    public static TeamFigureModel WithheldFigure { get; } = new(true, null, null, null, null);

    #endregion
}
