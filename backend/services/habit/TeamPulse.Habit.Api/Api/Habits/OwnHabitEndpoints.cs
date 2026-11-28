using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Habits.Api.Habits.Contracts;
using TeamPulse.Habits.Application.Habits.Commands;
using TeamPulse.Habits.Application.Habits.Queries;

namespace TeamPulse.Habits.Api.Habits;

/// <summary>
/// The caller's own habits (US1, US3; contracts/openapi/habit.yaml): list, create, read, edit and
/// status. <c>{habitId:guid}</c> keeps <c>/api/habits/team</c> from matching. Query values bind as
/// strings, so the handlers validate them.
/// </summary>
public static class OwnHabitEndpoints
{
    #region Public methods

    /// <summary>Maps the operations.</summary>
    /// <param name="habits">The <c>/api/habits</c> route group.</param>
    public static void Map(RouteGroupBuilder habits)
    {
        ArgumentNullException.ThrowIfNull(habits);
        habits.MapGet(string.Empty, ListAsync).WithName("listOwnHabits");
        habits.MapPost(string.Empty, CreateAsync).WithName("createHabit")
            .ProducesProblem(StatusCodes.Status409Conflict);
        habits.MapGet("/{habitId:guid}", GetAsync).WithName("getHabit")
            .ProducesProblem(StatusCodes.Status404NotFound);
        habits.MapPut("/{habitId:guid}", UpdateAsync).WithName("updateHabit")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        habits.MapPut("/{habitId:guid}/status", SetStatusAsync).WithName("setHabitStatus")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    #endregion

    #region Private methods

    /// <summary><c>GET /api/habits</c>: one page of the caller's own habits.</summary>
    private static async Task<Results<Ok<PagedResponse<HabitResponse>>, ValidationProblem, ProblemHttpResult>> ListAsync(
        string? q,
        string? activityType,
        [FromQuery] string?[]? status,
        string? page,
        string? pageSize,
        CallerContext caller,
        ListOwnHabitsHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ListOwnHabitsQuery(q, activityType, status, page, pageSize), caller, cancellationToken);
        return ApiResults.From(result, habits => TypedResults.Ok(habits.MapItems(HabitResponse.From)));
    }

    /// <summary><c>POST /api/habits</c>: creates a habit, <c>201</c> with its <c>Location</c>.</summary>
    private static async Task<Results<Created<HabitResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateHabitRequest? request, CallerContext caller, CreateHabitHandler handler, CancellationToken cancellationToken)
    {
        var command = new CreateHabitCommand(request?.Name, request?.Description, request?.ActivityType, request?.Visibility);
        var result = await handler.HandleAsync(command, caller, cancellationToken);
        return ApiResults.From(result, habit => TypedResults.Created($"/api/habits/{habit.Id:D}", HabitResponse.From(habit)));
    }

    /// <summary><c>GET /api/habits/{habitId}</c>: one habit for its owner or a teammate.</summary>
    private static async Task<Results<Ok<HabitResponse>, ProblemHttpResult>> GetAsync(
        Guid habitId, CallerContext caller, GetHabitHandler handler, CancellationToken cancellationToken)
    {
        // No field to validate, so no 400: the contract declares 200, 401 and 404 only.
        var result = await handler.HandleAsync(new GetHabitQuery(habitId), caller, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(HabitResponse.From(result.Value!)) : result.Failure.ToProblem();
    }

    /// <summary><c>PUT /api/habits/{habitId}</c>: edits the name, description and visibility.</summary>
    private static async Task<Results<Ok<HabitResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid habitId, UpdateHabitRequest? request, CallerContext caller, UpdateHabitHandler handler, CancellationToken cancellationToken)
    {
        var command = new UpdateHabitCommand(habitId, request?.Name, request?.Description, request?.Visibility, request?.ActivityType);
        var result = await handler.HandleAsync(command, caller, cancellationToken);
        return ApiResults.From(result, habit => TypedResults.Ok(HabitResponse.From(habit)));
    }

    /// <summary><c>PUT /api/habits/{habitId}/status</c>: completes or archives the habit.</summary>
    private static async Task<Results<Ok<HabitResponse>, ValidationProblem, ProblemHttpResult>> SetStatusAsync(
        Guid habitId, SetHabitStatusRequest? request, CallerContext caller, SetHabitStatusHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SetHabitStatusCommand(habitId, request?.Status), caller, cancellationToken);
        return ApiResults.From(result, habit => TypedResults.Ok(HabitResponse.From(habit)));
    }

    #endregion
}
