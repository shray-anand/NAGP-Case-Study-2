using System.Text.Json;
using TeamPulse.Insight.Application.Privacy;
using TeamPulse.Insight.Application.TeamAnalytics.Models;
using TeamPulse.Insight.Application.Validation;

namespace TeamPulse.Insight.Tests.Unit;

/// <summary>
/// The team aggregate policy (data-model.md section 9 <c>TeamAggregatePolicy</c>, task T030, FR-010,
/// FR-011, FR-014, research R7, D25): every <c>policy</c> case in cases.json, the minimum group size at its
/// boundary, combined figures over mixed buckets, and the subtraction property.
/// </summary>
public sealed class TeamAggregatePolicyTests
{
    #region Constants and fields

    /// <summary>The seed of the subtraction property test; printed on failure.</summary>
    private const int PropertySeed = 20261204;

    /// <summary>A day of the fixed range.</summary>
    private static readonly DateOnly Day = new(2026, 3, 10);

    #endregion

    #region Properties

    /// <summary>The <c>policy</c> cases, by name.</summary>
    public static TheoryData<string> Policies => AnalyticsCases.Names("policy");

    #endregion

    #region Tests

    /// <summary>Each policy case's total, days and per-type figures; a type missing from the case is entirely withheld.</summary>
    /// <param name="name">The case's name.</param>
    [Theory]
    [MemberData(nameof(Policies))]
    public void Matches_the_policy_case(string name)
    {
        var policy = AnalyticsCases.Case("policy", name);
        var range = policy.GetProperty("range");
        var to = AnalyticsCases.Date(range, "to");
        var filter = policy.TryGetProperty("activityType", out var type) ? type.GetString() : null;
        var buckets = policy.GetProperty("buckets").EnumerateArray()
            .Select(b => new TeamBucket(
                AnalyticsCases.Date(b, "date"),
                b.GetProperty("activityType").GetString()!,
                b.GetProperty("done").GetInt32(),
                b.GetProperty("missed").GetInt32(),
                b.GetProperty("contributors").EnumerateArray().Select(c => c.GetString()!).ToHashSet()))
            .ToList();
        var model = TeamAggregatePolicy.Build(Guid.NewGuid(), new AnalyticsRange(to, AnalyticsCases.Date(range, "from"), to, filter), buckets);

        var expected = policy.GetProperty("expected");
        AssertFigure(expected.GetProperty("total"), model.Total);
        AssertDays(expected.GetProperty("days"), model.Days);
        var expectedTypes = expected.GetProperty("activityTypes");
        Assert.Equal(filter is null ? ActivityTypes.All : [filter], model.ActivityTypes.Select(t => t.ActivityType));
        foreach (var typeModel in model.ActivityTypes)
        {
            if (expectedTypes.TryGetProperty(typeModel.ActivityType, out var expectedType))
            {
                AssertFigure(expectedType.GetProperty("total"), typeModel.Total);
                AssertDays(expectedType.GetProperty("days"), typeModel.Days);
            }
            else
            {
                Assert.True(typeModel.Total.Withheld, typeModel.ActivityType);
                Assert.All(typeModel.Days, d => Assert.Equal(TeamFigureModel.WithheldFigure, d.Figure));
            }
        }
    }

    /// <summary>A bucket is shown from 3 contributors: 0 (missing), 1 and 2 are withheld with every count null.</summary>
    /// <param name="contributors">The number of contributors; 0 means no bucket.</param>
    /// <param name="shown">Whether the bucket is shown.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void A_bucket_is_shown_from_3_contributors(int contributors, bool shown)
    {
        var bucket = contributors == 0 ? null : Bucket("exercise", contributors, done: contributors, missed: 1);

        var figure = TeamAggregatePolicy.Bucket(bucket);

        Assert.Equal(3, TeamAggregatePolicy.MinimumGroupSize);
        if (shown)
        {
            Assert.Equal(new TeamFigureModel(false, contributors, contributors, 1, Rate(contributors, 1)), figure);
        }
        else
        {
            Assert.Equal(new TeamFigureModel(true, null, null, null, null), figure);
        }
    }

    /// <summary>A combined figure sums the shown buckets only, counts the union of their contributors, and is withheld with none shown.</summary>
    [Fact]
    public void Combined_figures_use_shown_buckets_only()
    {
        var shownA = new TeamBucket(Day, "exercise", 3, 0, Members("a", "b", "c"));
        var shownB = new TeamBucket(Day, "sleep", 1, 2, Members("c", "d", "e"));
        var withheld = new TeamBucket(Day, "hydration", 2, 0, Members("a", "f"));

        Assert.Equal(new TeamFigureModel(false, 5, 4, 2, 67), TeamAggregatePolicy.Combine([shownA, shownB, withheld]));
        Assert.Equal(TeamFigureModel.WithheldFigure, TeamAggregatePolicy.Combine([withheld]));
        Assert.Equal(TeamFigureModel.WithheldFigure, TeamAggregatePolicy.Combine([]));
    }

    /// <summary>
    /// Research R7, D25: changing withheld buckets (keeping them under 3 contributors) leaves every figure of
    /// the response unchanged, so no difference of shown figures can reveal a withheld bucket.
    /// </summary>
    [Fact]
    public void No_difference_of_figures_reveals_a_withheld_bucket()
    {
        var random = new Random(PropertySeed);
        var range = new AnalyticsRange(Day.AddDays(4), Day, Day.AddDays(4), null);
        string[] pool = ["m1", "m2", "m3", "m4", "m5", "m6"];
        for (var round = 0; round < 200; round++)
        {
            var buckets = new List<TeamBucket>();
            foreach (var date in range.Dates)
            {
                foreach (var type in ActivityTypes.All)
                {
                    var size = random.Next(0, 6);
                    if (size > 0)
                    {
                        buckets.Add(new TeamBucket(date, type, random.Next(0, 10), random.Next(0, 10), Members(Pick(random, pool, size))));
                    }
                }
            }

            var changed = buckets
                .Select(b => TeamAggregatePolicy.IsShown(b)
                    ? b
                    : b with { Done = random.Next(0, 50), Missed = random.Next(0, 50), Contributors = Members(Pick(random, pool, random.Next(1, 3))) })
                .ToList();
            // A withheld bucket may also appear where there was none.
            var date0 = range.Dates[random.Next(range.Dates.Count)];
            var type0 = ActivityTypes.All[random.Next(ActivityTypes.All.Count)];
            if (!changed.Any(b => b.Date == date0 && b.ActivityType == type0))
            {
                changed.Add(new TeamBucket(date0, type0, 7, 7, Members(Pick(random, pool, 2))));
            }

            var before = JsonSerializer.Serialize(TeamAggregatePolicy.Build(Guid.Empty, range, buckets));
            var after = JsonSerializer.Serialize(TeamAggregatePolicy.Build(Guid.Empty, range, changed));
            Assert.True(before == after, $"Seed {PropertySeed}, round {round}: changing withheld buckets changed a figure.");
        }
    }

    #endregion

    #region Private methods

    /// <summary>Checks a figure against a case's <c>{ withheld: true }</c> or counts.</summary>
    private static void AssertFigure(JsonElement expected, TeamFigureModel actual)
    {
        if (expected.TryGetProperty("withheld", out var withheld) && withheld.GetBoolean())
        {
            Assert.Equal(TeamFigureModel.WithheldFigure, actual);
            return;
        }

        Assert.Equal(
            new TeamFigureModel(
                false,
                expected.GetProperty("contributors").GetInt32(),
                expected.GetProperty("done").GetInt32(),
                expected.GetProperty("missed").GetInt32(),
                expected.GetProperty("completionRate").GetInt32()),
            actual);
    }

    /// <summary>Checks one day figure per date.</summary>
    private static void AssertDays(JsonElement expected, IReadOnlyList<TeamDayFigureModel> actual)
    {
        var days = expected.EnumerateArray().ToList();
        Assert.Equal(days.Count, actual.Count);
        for (var i = 0; i < days.Count; i++)
        {
            Assert.Equal(AnalyticsCases.Date(days[i], "date"), actual[i].Date);
            AssertFigure(days[i], actual[i].Figure);
        }
    }

    /// <summary>A bucket on <see cref="Day"/> with <paramref name="contributors"/> fresh members.</summary>
    private static TeamBucket Bucket(string type, int contributors, int done, int missed) =>
        new(Day, type, done, missed, Enumerable.Range(0, contributors).Select(i => $"m{i}").ToHashSet());

    /// <summary>A contributor set.</summary>
    private static HashSet<string> Members(params string[] ids) => new(ids, StringComparer.Ordinal);

    /// <summary><paramref name="count"/> distinct members of <paramref name="pool"/>.</summary>
    private static string[] Pick(Random random, string[] pool, int count) => [.. pool.OrderBy(_ => random.Next()).Take(count)];

    /// <summary>The expected rate.</summary>
    private static int Rate(int done, int missed) => ((200 * done) + done + missed) / (2 * (done + missed));

    #endregion
}
