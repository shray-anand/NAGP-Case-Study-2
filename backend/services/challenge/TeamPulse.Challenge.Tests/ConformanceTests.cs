using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.Challenge.Tests;

/// <summary>The shared platform behaviour and, for a public API, its contract (research R6).</summary>
public sealed class ConformanceTests(TeamPulseFactory<Program> factory)
    : ServiceConformanceTests<Program>(factory), IClassFixture<TeamPulseFactory<Program>>
{
    #region Properties

    /// <summary>
    /// The slice 6 operations committed to <c>contracts/openapi/challenge.yaml</c> before their code
    /// (constitution Principle III). Each is removed from this set by the task that implements it.
    /// </summary>
    protected override IReadOnlySet<string> PendingOperationIds { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "listChallenges",
        "createChallenge",
        "getChallenge",
        "deleteChallenge",
        "joinChallenge",
        "getMyProgress",
        "getLeaderboard",
        "getMyBadges",
    };

    #endregion
}
