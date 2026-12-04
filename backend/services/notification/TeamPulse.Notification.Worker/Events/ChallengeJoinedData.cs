using System.Text.Json;

namespace TeamPulse.Notification.Events;

/// <summary>The <c>data</c> of <c>ChallengeJoined</c>, mirroring <c>contracts/events/challenge-joined.schema.json</c> (research R4).</summary>
/// <param name="ChallengeId">The challenge.</param>
/// <param name="UserId">The member who joined.</param>
/// <param name="TeamId">The team the member takes part for.</param>
/// <param name="ActivityType">One of <see cref="EventCatalog.ActivityTypes"/>.</param>
/// <param name="StartDate">The challenge's first day.</param>
/// <param name="EndDate">The challenge's last day.</param>
/// <param name="Target">Done days per participant, 1 to 90.</param>
/// <param name="JoinedOn">The day the member joined.</param>
public sealed record ChallengeJoinedData(
    Guid ChallengeId,
    Guid UserId,
    Guid TeamId,
    string ActivityType,
    DateOnly StartDate,
    DateOnly EndDate,
    int Target,
    DateOnly JoinedOn)
{
    #region Public methods

    /// <summary>Reads and checks <paramref name="data"/>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem, naming the path and the check; null when valid.</param>
    /// <returns>The data, or null after a problem.</returns>
    public static ChallengeJoinedData? Read(JsonElement data, out string? problem)
    {
        var reader = new StrictObject(data, "data");
        var result = new ChallengeJoinedData(
            reader.Uuid("challengeId"),
            reader.Uuid("userId"),
            reader.Uuid("teamId"),
            reader.Enum("activityType", EventCatalog.ActivityTypes),
            reader.Date("startDate"),
            reader.Date("endDate"),
            reader.Integer("target", 1, 90),
            reader.Date("joinedOn"));
        reader.RejectUndeclared();
        problem = reader.FirstProblem;
        return problem is null ? result : null;
    }

    #endregion
}
