using System.Globalization;
using TeamPulse.Insight.Application.MemberAnalytics;
using TeamPulse.Insight.Application.MemberAnalytics.Models;

namespace TeamPulse.Insight.Tests.Unit;

/// <summary>
/// The streak trend read-off of data-model.md section 6 <c>AnalyticsRules</c> against every <c>members</c>
/// case in cases.json (task T016): the trend, the longest run in range and the best streak, including a
/// run that starts before the range and a reported longest streak above every run in range.
/// </summary>
public sealed class StreakTrendTests
{
    #region Properties

    /// <summary>The <c>members</c> cases, by name.</summary>
    public static TheoryData<string> Members => AnalyticsCases.Names("members");

    #endregion

    #region Tests

    /// <summary>Each member case's expected trend, longest run in range and best streak, per type.</summary>
    /// <param name="name">The case's name.</param>
    [Theory]
    [MemberData(nameof(Members))]
    public void Matches_the_member_case(string name)
    {
        var memberCase = AnalyticsCases.Case("members", name);
        var range = memberCase.GetProperty("range");
        var from = AnalyticsCases.Date(range, "from");
        var to = AnalyticsCases.Date(range, "to");
        var expected = memberCase.GetProperty("expected");
        var longest = memberCase.TryGetProperty("longestStreaks", out var streaks)
            ? streaks.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32())
            : [];
        var habits = memberCase.GetProperty("habits").EnumerateArray()
            .Select(h =>
            {
                var habitId = h.GetProperty("habitId").GetString()!;
                var runs = expected.GetProperty("runs").GetProperty(habitId).EnumerateArray().Select(r => Run(r.GetString()!)).ToList();
                return new HabitRunsRecord(h.GetProperty("activityType").GetString(), runs, longest.TryGetValue(habitId, out var n) ? n : null);
            })
            .ToList();

        var expectedTrend = expected.GetProperty("trend").EnumerateArray()
            .Select(p => (Type: p.GetProperty("activityType").GetString()!, Date: AnalyticsCases.Date(p, "date"), Streak: p.GetProperty("streak").GetInt32()))
            .ToList();
        foreach (var type in expected.GetProperty("bestStreak").EnumerateObject().Select(p => p.Name))
        {
            var trend = StreakTrend.For(habits, type, from, to);
            Assert.Equal(to.DayNumber - from.DayNumber + 1, trend.Points.Count);
            Assert.Equal(
                expectedTrend.Where(p => p.Type == type).Select(p => (p.Date, p.Streak)),
                trend.Points.Where(p => p.Streak != 0).Select(p => (p.Date, p.Streak)));
            Assert.Equal(expected.GetProperty("longestRunInRange").GetProperty(type).GetInt32(), trend.LongestRunInRange);
            Assert.Equal(expected.GetProperty("bestStreak").GetProperty(type).GetInt32(), trend.BestStreak);
        }
    }

    /// <summary>A habit without a type yet is left out, and a type with no habits has a zero trend.</summary>
    [Fact]
    public void Untyped_habits_are_left_out()
    {
        var day = new DateOnly(2026, 3, 10);
        HabitRunsRecord[] habits = [new(null, [new HabitRun(day, day)], 4)];

        var trend = StreakTrend.For(habits, "exercise", day, day);

        Assert.Equal([new StreakPointModel(day, 0)], trend.Points);
        Assert.Equal(0, trend.BestStreak);
    }

    #endregion

    #region Private methods

    /// <summary>Parses <c>"&lt;start&gt;/&lt;end&gt;"</c>.</summary>
    private static HabitRun Run(string text)
    {
        var parts = text.Split('/');
        return new HabitRun(
            DateOnly.ParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateOnly.ParseExact(parts[1], "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    #endregion
}
