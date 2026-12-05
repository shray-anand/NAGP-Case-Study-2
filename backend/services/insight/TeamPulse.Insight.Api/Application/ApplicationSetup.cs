using Microsoft.Extensions.DependencyInjection.Extensions;
using TeamPulse.Insight.Application.MemberAnalytics.Queries;
using TeamPulse.Insight.Application.TeamAnalytics.Queries;

namespace TeamPulse.Insight.Application;

/// <summary>Registers the Insight service's use cases.</summary>
public static class ApplicationSetup
{
    #region Public methods

    /// <summary>Registers every handler (scoped, one per request) and the system clock.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddInsightApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<GetMyAnalyticsHandler>();
        services.AddScoped<GetTeamAnalyticsHandler>();
        return services;
    }

    #endregion
}
