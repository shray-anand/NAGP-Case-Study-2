using TeamPulse.Insight.Application.MemberAnalytics;
using TeamPulse.Insight.Application.TeamAnalytics.Models;
using TeamPulse.Insight.Application.Validation;

namespace TeamPulse.Insight.Application.Privacy;

/// <summary>
/// The team aggregate policy (data-model.md section 9 <c>TeamAggregatePolicy</c>, FR-010, FR-011, FR-014,
/// research R7, D25): the only code that decides whether a team figure is shown. A bucket (one day, one
/// type) is shown when it has at least <see cref="MinimumGroupSize"/> distinct contributors; a missing
/// bucket is withheld. A combined figure is built from the shown buckets it covers only, with the size of
/// the union of their contributors, and is withheld when none of them is shown. So every number a reader
/// sees is a sum of buckets they can also see, and no difference of figures reveals a withheld one. The
/// contributor sets never leave this class.
/// </summary>
public static class TeamAggregatePolicy
{
    #region Constants and fields

    /// <summary>The fewest distinct contributors a figure needs to be shown (system design Q7).</summary>
    public const int MinimumGroupSize = 3;

    #endregion

    #region Public methods

    /// <summary>Builds every figure of a team's analytics from its stored buckets.</summary>
    /// <param name="teamId">The team.</param>
    /// <param name="range">The validated range and filter.</param>
    /// <param name="buckets">The team's stored buckets; any outside the range or the selected types are ignored.</param>
    /// <returns>The analytics, each figure shown or withheld.</returns>
    public static TeamAnalyticsModel Build(Guid teamId, AnalyticsRange range, IEnumerable<TeamBucket> buckets)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(buckets);
        var types = range.SelectedTypes;
        var selected = buckets
            .Where(b => b.Date >= range.From && b.Date <= range.To && types.Contains(b.ActivityType, StringComparer.Ordinal))
            .ToList();
        var byKey = selected.ToDictionary(b => (b.Date, b.ActivityType));
        var dates = range.Dates;

        var days = dates.Select(date => new TeamDayFigureModel(date, Combine(selected.Where(b => b.Date == date)))).ToList();
        var perType = types
            .Select(type => new TeamActivityTypeModel(
                type,
                Combine(selected.Where(b => string.Equals(b.ActivityType, type, StringComparison.Ordinal))),
                dates.Select(date => new TeamDayFigureModel(date, Bucket(byKey.GetValueOrDefault((date, type))))).ToList()))
            .ToList();
        return new TeamAnalyticsModel(teamId, range.From, range.To, range.ActivityType, MinimumGroupSize, Combine(selected), days, perType);
    }

    /// <summary>Whether a bucket is shown: it exists and has at least <see cref="MinimumGroupSize"/> contributors.</summary>
    /// <param name="bucket">The bucket, or null when there is no data.</param>
    /// <returns>True when shown.</returns>
    public static bool IsShown(TeamBucket? bucket) => bucket is not null && bucket.Contributors.Count >= MinimumGroupSize;

    /// <summary>A single bucket's figure: itself when shown, otherwise withheld.</summary>
    /// <param name="bucket">The bucket, or null when there is no data.</param>
    /// <returns>The figure.</returns>
    public static TeamFigureModel Bucket(TeamBucket? bucket) => bucket is null ? TeamFigureModel.WithheldFigure : Combine([bucket]);

    /// <summary>
    /// A combined figure: the sums of the shown buckets of <paramref name="buckets"/> and the size of the
    /// union of their contributors; withheld when none is shown.
    /// </summary>
    /// <param name="buckets">The buckets the figure covers.</param>
    /// <returns>The figure.</returns>
    public static TeamFigureModel Combine(IEnumerable<TeamBucket> buckets)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        var shown = buckets.Where(IsShown).ToList();
        if (shown.Count == 0)
        {
            return TeamFigureModel.WithheldFigure;
        }

        var contributors = new HashSet<string>(StringComparer.Ordinal);
        int done = 0, missed = 0;
        foreach (var bucket in shown)
        {
            contributors.UnionWith(bucket.Contributors);
            done += bucket.Done;
            missed += bucket.Missed;
        }

        return new TeamFigureModel(false, contributors.Count, done, missed, CompletionRate.Of(done, missed));
    }

    #endregion
}
