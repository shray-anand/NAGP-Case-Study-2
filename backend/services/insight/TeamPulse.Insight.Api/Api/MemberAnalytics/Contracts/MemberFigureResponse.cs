using TeamPulse.Insight.Application.MemberAnalytics.Models;

namespace TeamPulse.Insight.Api.MemberAnalytics.Contracts;

/// <summary>A member's figure (<c>MemberFigure</c> in insight.yaml).</summary>
/// <param name="Done">Entries marked done.</param>
/// <param name="Missed">Entries marked missed.</param>
/// <param name="CompletionRate">The completion rate, or null with no entries.</param>
/// <param name="Completed">Habits marked completed.</param>
public sealed record MemberFigureResponse(int Done, int Missed, int? CompletionRate, int Completed)
{
    #region Public methods

    /// <summary>Maps the use case's figure.</summary>
    /// <param name="figure">The figure.</param>
    /// <returns>The response.</returns>
    public static MemberFigureResponse From(MemberFigureModel figure)
    {
        ArgumentNullException.ThrowIfNull(figure);
        return new MemberFigureResponse(figure.Done, figure.Missed, figure.CompletionRate, figure.Completed);
    }

    #endregion
}
