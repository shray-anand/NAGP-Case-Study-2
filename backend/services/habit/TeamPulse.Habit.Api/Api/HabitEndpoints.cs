using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Habits.Application;

namespace TeamPulse.Habits.Api;

/// <summary>
/// Every Habit operation, under <c>/api/habits</c> (contracts/openapi/habit.yaml, research R8). All
/// of them need a signed-in caller of any role, and none takes a user identifier. Each declares
/// exactly the response codes of its contract operation, binds query values as strings so the handler
/// validates them, and maps the handler's result to HTTP. <c>{habitId:guid}</c> keeps
/// <c>/api/habits/team</c> from matching it.
/// </summary>
public static class HabitEndpoints
{
    #region Public methods

    /// <summary>Maps the Habit API.</summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application, for chaining.</returns>
    public static WebApplication MapHabitApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var api = app.MapTeamPulseApi()
            .WithTags("Habits")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        api.MapGet(string.Empty, ListOwnAsync).WithName("listOwnHabits");
        api.MapPost(string.Empty, CreateAsync).WithName("createHabit")
            .ProducesProblem(StatusCodes.Status409Conflict);
        api.MapGet("/team", ListTeamAsync).WithName("listTeamHabits");
        api.MapGet("/{habitId:guid}", GetAsync).WithName("getHabit")
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapPut("/{habitId:guid}", UpdateAsync).WithName("updateHabit")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        api.MapPut("/{habitId:guid}/status", SetStatusAsync).WithName("setHabitStatus")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return app;
    }

    #endregion

    #region Private methods

    /// <summary><c>GET /api/habits</c>: one page of the caller's own habits.</summary>
    private static async Task<Results<Ok<PagedResponse<HabitView>>, ValidationProblem, ProblemHttpResult>> ListOwnAsync(
        string? q,
        string? activityType,
        [FromQuery] string?[]? status,
        string? page,
        string? pageSize,
        CallerContext caller,
        ListOwnHabitsHandler handler,
        CancellationToken cancellationToken) =>
        ToResponse(await handler.HandleAsync(q, activityType, status, page, pageSize, caller, cancellationToken), value => TypedResults.Ok(value));

    /// <summary><c>POST /api/habits</c>: creates a habit, <c>201</c> with its <c>Location</c>.</summary>
    private static async Task<Results<Created<HabitView>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateHabitRequest? request, CallerContext caller, CreateHabitHandler handler, CancellationToken cancellationToken)
    {
        var input = new HabitInput(request?.Name, request?.Description, request?.ActivityType, request?.Visibility);
        var result = await handler.HandleAsync(input, caller, cancellationToken);
        return result.Failure switch
        {
            null => TypedResults.Created($"/api/habits/{result.Value!.Id:D}", result.Value),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };
    }

    /// <summary><c>GET /api/habits/team</c>: one page of teammates' shared habits.</summary>
    private static async Task<Results<Ok<PagedResponse<TeamHabitView>>, ValidationProblem, ProblemHttpResult>> ListTeamAsync(
        string? q,
        string? activityType,
        string? page,
        string? pageSize,
        CallerContext caller,
        ListTeamHabitsHandler handler,
        CancellationToken cancellationToken) =>
        ToResponse(await handler.HandleAsync(q, activityType, page, pageSize, caller, cancellationToken), value => TypedResults.Ok(value));

    /// <summary><c>GET /api/habits/{habitId}</c>: one habit for its owner or a teammate.</summary>
    private static async Task<Results<Ok<HabitView>, ProblemHttpResult>> GetAsync(
        Guid habitId, CallerContext caller, GetHabitHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(habitId, caller, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Failure.ToProblem();
    }

    /// <summary><c>PUT /api/habits/{habitId}</c>: edits the name, description and visibility.</summary>
    private static async Task<Results<Ok<HabitView>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        Guid habitId, UpdateHabitRequest? request, CallerContext caller, UpdateHabitHandler handler, CancellationToken cancellationToken)
    {
        var input = new HabitInput(request?.Name, request?.Description, request?.ActivityType, request?.Visibility);
        return ToResponse(await handler.HandleAsync(habitId, input, caller, cancellationToken), value => TypedResults.Ok(value));
    }

    /// <summary><c>PUT /api/habits/{habitId}/status</c>: completes or archives the habit.</summary>
    private static async Task<Results<Ok<HabitView>, ValidationProblem, ProblemHttpResult>> SetStatusAsync(
        Guid habitId, SetHabitStatusRequest? request, CallerContext caller, SetHabitStatusHandler handler, CancellationToken cancellationToken) =>
        ToResponse(await handler.HandleAsync(habitId, request?.Status, caller, cancellationToken), value => TypedResults.Ok(value));

    /// <summary>The success response, a validation problem for field errors, or a problem for any other failure.</summary>
    private static Results<TSuccess, ValidationProblem, ProblemHttpResult> ToResponse<TValue, TSuccess>(Result<TValue> result, Func<TValue, TSuccess> success)
        where TSuccess : IResult => result.Failure switch
        {
            null => success(result.Value!),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };

    #endregion
}
