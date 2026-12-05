using TeamPulse.Insight.Application.MemberAnalytics.Models;

namespace TeamPulse.Insight.Api.MemberAnalytics.Contracts;

/// <summary>One day of a streak trend (<c>StreakPoint</c> in insight.yaml).</summary>
/// <param name="Date">The day.</param>
/// <param name="Streak">The trend's value on that day.</param>
public sealed record StreakPointResponse(DateOnly Date, int Streak)
{
    #region Public methods

    /// <summary>Maps the use case's point.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The response.</returns>
    public static StreakPointResponse From(StreakPointModel point)
    {
        ArgumentNullException.ThrowIfNull(point);
        return new StreakPointResponse(point.Date, point.Streak);
    }

    #endregion
}
