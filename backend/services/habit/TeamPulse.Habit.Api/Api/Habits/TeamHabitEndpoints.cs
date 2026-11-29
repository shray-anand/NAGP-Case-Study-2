using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Habits.Api.Habits.Contracts;
using TeamPulse.Habits.Application.Habits.Queries;

namespace TeamPulse.Habits.Api.Habits;

/// <summary><c>GET /api/habits/team</c>: the habits the caller's teammates share with the team (US5).</summary>
public static class TeamHabitEndpoints
{
    #region Public methods

    /// <summary>Maps the operation.</summary>
    /// <param name="habits">The <c>/api/habits</c> route group.</param>
    public static void Map(RouteGroupBuilder habits)
    {
        ArgumentNullException.ThrowIfNull(habits);
        habits.MapGet("/team", ListAsync).WithName("listTeamHabits");
    }

    #endregion

    #region Private methods

    /// <summary>One page of teammates' shared habits.</summary>
    private static async Task<Results<Ok<PagedResponse<TeamHabitResponse>>, ValidationProblem, ProblemHttpResult>> ListAsync(
        string? q,
        string? activityType,
        string? page,
        string? pageSize,
        CallerContext caller,
        ListTeamHabitsHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ListTeamHabitsQuery(q, activityType, page, pageSize), caller, cancellationToken);
        return ApiResults.From(result, habits => TypedResults.Ok(habits.MapItems(TeamHabitResponse.From)));
    }

    #endregion
}
