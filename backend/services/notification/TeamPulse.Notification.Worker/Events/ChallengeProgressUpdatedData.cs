using System.Text.Json;

namespace TeamPulse.Notification.Events;

/// <summary>
/// The <c>data</c> of <c>ChallengeProgressUpdated</c>, mirroring
/// <c>contracts/events/challenge-progress-updated.schema.json</c> (research R4). A team aggregate:
/// it names no member.
/// </summary>
/// <param name="ChallengeId">The challenge.</param>
/// <param name="TeamId">The team.</param>
/// <param name="Score">The team's counted days, from 0.</param>
/// <param name="PercentComplete">The team's progress, 0 to 100.</param>
/// <param name="Participants">The team's participants, from 1: the Challenge service's own count (research R8).</param>
public sealed record ChallengeProgressUpdatedData(Guid ChallengeId, Guid TeamId, int Score, int PercentComplete, int Participants)
{
    #region Public methods

    /// <summary>Reads and checks <paramref name="data"/>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem, naming the path and the check; null when valid.</param>
    /// <returns>The data, or null after a problem.</returns>
    public static ChallengeProgressUpdatedData? Read(JsonElement data, out string? problem)
    {
        var reader = new StrictObject(data, "data");
        var result = new ChallengeProgressUpdatedData(
            reader.Uuid("challengeId"),
            reader.Uuid("teamId"),
            reader.Integer("score", 0),
            reader.Integer("percentComplete", 0, 100),
            reader.Integer("participants", 1));
        reader.RejectUndeclared();
        problem = reader.FirstProblem;
        return problem is null ? result : null;
    }

    #endregion
}
