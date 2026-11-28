using Microsoft.Extensions.DependencyInjection.Extensions;
using TeamPulse.Habits.Application.Habits.Commands;
using TeamPulse.Habits.Application.Habits.Queries;

namespace TeamPulse.Habits.Application;

/// <summary>Registers the Habit service's use cases.</summary>
public static class ApplicationSetup
{
    #region Public methods

    /// <summary>Registers every handler (scoped, one per request) and the system clock.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddHabitApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<CreateHabitHandler>();
        services.AddScoped<ListOwnHabitsHandler>();
        services.AddScoped<ListTeamHabitsHandler>();
        services.AddScoped<GetHabitHandler>();
        services.AddScoped<UpdateHabitHandler>();
        services.AddScoped<SetHabitStatusHandler>();
        return services;
    }

    #endregion
}
