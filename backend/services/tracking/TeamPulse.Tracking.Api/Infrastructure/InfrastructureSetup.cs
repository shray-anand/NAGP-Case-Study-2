using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Domain.Entries;
using TeamPulse.Tracking.Infrastructure.Habits;
using TeamPulse.Tracking.Infrastructure.Persistence;
using TeamPulse.Tracking.Infrastructure.Queries;
using TeamPulse.Tracking.Infrastructure.Repositories;
using TeamPulse.Tracking.Infrastructure.Streaks;

namespace TeamPulse.Tracking.Infrastructure;

/// <summary>Registers Event Tracking's database, outbox, Habit client and the adapters behind its interfaces.</summary>
public static class InfrastructureSetup
{
    #region Public methods

    /// <summary>
    /// Registers the Postgres database (<c>Database__*</c>, migrations at startup), the transactional
    /// outbox (<c>Events__*</c>, <c>Outbox__*</c>), the validated <c>HabitApi__*</c> settings and the
    /// typed <see cref="HabitClient"/>, plus the repository, queries and unit of work (all scoped). Also
    /// the validated <c>Streaks__*</c> settings, the streak store's DynamoDB client and its queries.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static WebApplicationBuilder AddTrackingInfrastructure(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddTeamPulsePostgres<TrackingDbContext>();
        builder.AddTeamPulseOutbox<TrackingDbContext>();
        var services = builder.Services;
        services.AddScoped<IActivityEntryRepository, ActivityEntryRepository>();
        services.AddScoped<IEntryQueries, EntryQueries>();
        services.AddScoped<ITrackingUnitOfWork, TrackingUnitOfWork>();

        services.AddOptions<HabitApiOptions>().BindConfiguration(HabitApiOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<HabitApiOptions>, HabitApiOptionsValidator>();
        services.AddHttpContextAccessor();
        services.AddHttpClient<IHabitLookup, HabitClient>((provider, client) =>
        {
            // The timeout is applied per call from the options; the client itself never gives up first.
            client.BaseAddress = new Uri(provider.GetRequiredService<IOptions<HabitApiOptions>>().Value.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        // The streak store, read-only (specs/004-event-pipeline-streaks research R8, R9).
        services.AddOptions<StreaksOptions>()
            .BindConfiguration(StreaksOptions.SectionName)
            .Configure<IConfiguration>((options, configuration) => options.Region ??= configuration[StreaksOptions.RegionSetting])
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<StreaksOptions>, StreaksOptionsValidator>();
        services.AddSingleton(provider => StreakStoreClient.Create(provider.GetRequiredService<IOptions<StreaksOptions>>().Value));
        services.AddScoped<IStreakQueries, DynamoStreakQueries>();
        services.AddHostedService<StreakStoreWarmup>();
        return builder;
    }

    #endregion
}
