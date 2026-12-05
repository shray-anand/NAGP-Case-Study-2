using TeamPulse.Insight.Application.MemberAnalytics;

namespace TeamPulse.Insight.Tests.Unit;

/// <summary>The completion rate of data-model.md section 6 <c>AnalyticsRules</c> against every <c>rates</c> case in cases.json (task T009).</summary>
public sealed class CompletionRateTests
{
    #region Properties

    /// <summary>The <c>rates</c> cases, by index.</summary>
    public static TheoryData<string> Rates => AnalyticsCases.Names("rates");

    #endregion

    #region Tests

    /// <summary>Each rate case: null at 0/0, otherwise the percentage rounded with halves up.</summary>
    /// <param name="index">The case's index.</param>
    [Theory]
    [MemberData(nameof(Rates))]
    public void Matches_the_rate_case(string index)
    {
        var rate = AnalyticsCases.Case("rates", index);
        var expected = rate.GetProperty("expected");
        var actual = CompletionRate.Of(rate.GetProperty("done").GetInt32(), rate.GetProperty("missed").GetInt32());

        Assert.Equal(expected.ValueKind == System.Text.Json.JsonValueKind.Null ? null : expected.GetInt32(), actual);
    }

    /// <summary>1 of 8 is 12.5 %, which rounds up to 13, and 0 of 0 has no rate (README example).</summary>
    [Fact]
    public void Halves_round_up_and_no_entries_have_no_rate()
    {
        Assert.Equal(13, CompletionRate.Of(1, 7));
        Assert.Null(CompletionRate.Of(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CompletionRate.Of(-1, 2));
    }

    #endregion
}
