using System.Globalization;
using TeamPulse.Challenges.Domain.Challenges;

namespace TeamPulse.Challenges.Domain.Leaderboards;

/// <summary>
/// The leaderboard policy (FR-015, FR-016, FR-018, data-model.md section 12, research R9), applied on every
/// request by the service that owns the data, for every reader alike (constitution Principle I):
/// - teams below <see cref="MinimumGroupSize"/> participants show no figures and aren't ranked;
/// - ranked teams are ordered by percent complete, highest first, with competition ranking (1, 1, 3), then
///   by team ID; unranked teams follow, by team ID;
/// - <see cref="Results"/> says whether the standings can still change, and <see cref="FinalOn"/> from when
///   they can't.
/// </summary>
public sealed class Leaderboard
{
    #region Constants and fields

    /// <summary>The fewest participants a team needs before any of its figures is shown (system design Q7).</summary>
    public const int MinimumGroupSize = 3;

    /// <summary>
    /// How many days after the end the results become final: slice 4's logging window plus its tolerance
    /// at both ends, so "final" is never wrong (research R3).
    /// </summary>
    public const int DaysUntilFinal = 10;

    #endregion

    #region Constructors

    /// <summary>Creates the leaderboard from its parts.</summary>
    private Leaderboard(Guid challengeId, LeaderboardResults results, DateOnly finalOn, IReadOnlyList<LeaderboardRow> teams)
    {
        ChallengeId = challengeId;
        Results = results;
        FinalOn = finalOn;
        Teams = teams;
    }

    #endregion

    #region Properties

    /// <summary>The challenge.</summary>
    public Guid ChallengeId { get; }

    /// <summary>Not started, live, provisional or final on the reader's <c>today</c>.</summary>
    public LeaderboardResults Results { get; }

    /// <summary>The first day on which the standings can no longer change: the end date plus 10.</summary>
    public DateOnly FinalOn { get; }

    /// <summary>Every team with at least one participant, ranked teams first; empty when nobody has joined.</summary>
    public IReadOnlyList<LeaderboardRow> Teams { get; }

    #endregion

    #region Public methods

    /// <summary>Builds the leaderboard of <paramref name="challenge"/> from its stored standings, for a reader on <paramref name="today"/>.</summary>
    /// <param name="challenge">The challenge.</param>
    /// <param name="standings">Every stored team standing of the challenge, in any order.</param>
    /// <param name="today">The reader's calendar day.</param>
    /// <returns>The leaderboard.</returns>
    public static Leaderboard Build(Challenge challenge, IEnumerable<StandingSnapshot> standings, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        ArgumentNullException.ThrowIfNull(standings);
        var all = standings.ToList();
        var ranked = all.Where(s => s.Participants >= MinimumGroupSize)
            .OrderByDescending(s => s.PercentComplete)
            .ThenBy(s => Key(s.TeamId), StringComparer.Ordinal)
            .ToList();
        var rows = ranked
            .Select(s => new LeaderboardRow(s.TeamId, true, 1 + ranked.Count(other => other.PercentComplete > s.PercentComplete), s.PercentComplete, s.Score, s.Participants))
            .Concat(all.Where(s => s.Participants < MinimumGroupSize)
                .OrderBy(s => Key(s.TeamId), StringComparer.Ordinal)
                .Select(s => new LeaderboardRow(s.TeamId, false, null, null, null, null)))
            .ToList();
        return new Leaderboard(challenge.Id, ResultsOn(challenge.Window, today), FinalOnFor(challenge.EndDate), rows);
    }

    /// <summary>Whether the standings of a challenge in <paramref name="window"/> can still change on <paramref name="today"/>.</summary>
    /// <param name="window">The challenge's dates.</param>
    /// <param name="today">The reader's calendar day.</param>
    /// <returns>Not started, live, provisional or final.</returns>
    public static LeaderboardResults ResultsOn(ChallengeWindow window, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(window);
        return today < window.StartDate ? LeaderboardResults.NotStarted
            : today <= window.EndDate ? LeaderboardResults.Live
            : today < FinalOnFor(window.EndDate) ? LeaderboardResults.Provisional
            : LeaderboardResults.Final;
    }

    /// <summary>The first day the standings of a challenge ending on <paramref name="endDate"/> can't change.</summary>
    /// <param name="endDate">The challenge's last day.</param>
    /// <returns><paramref name="endDate"/> plus <see cref="DaysUntilFinal"/>.</returns>
    public static DateOnly FinalOnFor(DateOnly endDate) => endDate.AddDays(DaysUntilFinal);

    #endregion

    #region Private methods

    /// <summary>The team ID as the stable ordering key: its canonical text.</summary>
    private static string Key(Guid teamId) => teamId.ToString("D", CultureInfo.InvariantCulture);

    #endregion
}
