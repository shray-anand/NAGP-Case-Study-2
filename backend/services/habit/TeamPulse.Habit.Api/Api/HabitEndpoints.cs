using TeamPulse.BuildingBlocks;
using TeamPulse.Habits.Api.Habits;

namespace TeamPulse.Habits.Api;

/// <summary>
/// Every Habit operation, under <c>/api/habits</c> (contracts/openapi/habit.yaml, research R8). All
/// of them need a signed-in caller of any role, and none takes a user identifier. Each declares
/// exactly the response codes of its contract operation.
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
        var habits = app.MapTeamPulseApi()
            .WithTags("Habits")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        OwnHabitEndpoints.Map(habits);
        TeamHabitEndpoints.Map(habits);
        return app;
    }

    #endregion
}
