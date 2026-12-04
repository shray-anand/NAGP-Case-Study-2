using Microsoft.Extensions.DependencyInjection.Extensions;
using TeamPulse.Challenges.Application.Badges.Queries;
using TeamPulse.Challenges.Application.Challenges.Commands;
using TeamPulse.Challenges.Application.Challenges.Queries;
using TeamPulse.Challenges.Application.Enrollments.Commands;
using TeamPulse.Challenges.Application.Enrollments.Queries;
using TeamPulse.Challenges.Application.Leaderboards.Queries;

namespace TeamPulse.Challenges.Application;

/// <summary>Registers the Challenge service's use cases.</summary>
public static class ApplicationSetup
{
    #region Public methods

    /// <summary>Registers every handler (scoped, one per request) and the system clock.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddChallengeApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<CreateChallengeHandler>();
        services.AddScoped<DeleteChallengeHandler>();
        services.AddScoped<GetChallengeHandler>();
        services.AddScoped<ListChallengesHandler>();
        services.AddScoped<JoinChallengeHandler>();
        services.AddScoped<GetMyProgressHandler>();
        services.AddScoped<GetLeaderboardHandler>();
        services.AddScoped<GetMyBadgesHandler>();
        return services;
    }

    #endregion
}
