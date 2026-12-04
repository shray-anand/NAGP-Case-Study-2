using TeamPulse.BuildingBlocks;
using TeamPulse.Challenges.Api.Badges;
using TeamPulse.Challenges.Api.Challenges;
using TeamPulse.Challenges.Api.Enrollments;
using TeamPulse.Challenges.Api.Leaderboards;

namespace TeamPulse.Challenges.Api;

/// <summary>
/// Every Challenge operation, under <c>/api/challenges</c> (contracts/openapi/challenge.yaml, research
/// R4). All of them need a signed-in caller; creating and deleting also need the admin role, checked by
/// the handlers. None takes a user identifier. Each declares exactly the response codes of its contract
/// operation.
/// </summary>
public static class ChallengeEndpoints
{
    #region Public methods

    /// <summary>Maps the Challenge API.</summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application, for chaining.</returns>
    public static WebApplication MapChallengeApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var challenges = app.MapTeamPulseApi()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        BadgeEndpoints.Map(challenges);
        ChallengeManagementEndpoints.Map(challenges);
        EnrollmentEndpoints.Map(challenges);
        LeaderboardEndpoints.Map(challenges);
        return app;
    }

    #endregion
}
