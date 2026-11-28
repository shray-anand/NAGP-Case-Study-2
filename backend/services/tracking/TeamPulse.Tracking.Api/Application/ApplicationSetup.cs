using Microsoft.Extensions.DependencyInjection.Extensions;
using TeamPulse.Tracking.Application.Entries.Commands;
using TeamPulse.Tracking.Application.Entries.Queries;

namespace TeamPulse.Tracking.Application;

/// <summary>Registers Event Tracking's use cases.</summary>
public static class ApplicationSetup
{
    #region Public methods

    /// <summary>Registers every handler (scoped, one per request) and the system clock.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddTrackingApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<LogActivityHandler>();
        services.AddScoped<ListEntriesHandler>();
        return services;
    }

    #endregion
}
