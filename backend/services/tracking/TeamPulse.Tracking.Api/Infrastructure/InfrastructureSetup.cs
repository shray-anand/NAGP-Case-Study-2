using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Tracking.Application;
using TeamPulse.Tracking.Application.Habits;
using TeamPulse.Tracking.Domain.Entries;
using TeamPulse.Tracking.Infrastructure.Habits;
using TeamPulse.Tracking.Infrastructure.Persistence;
using TeamPulse.Tracking.Infrastructure.Queries;
using TeamPulse.Tracking.Infrastructure.Repositories;

namespace TeamPulse.Tracking.Infrastructure;

/// <summary>Registers Event Tracking's database, outbox, Habit client and the adapters behind its interfaces.</summary>
public static class InfrastructureSetup
{
    #region Public methods

    /// <summary>
    /// Registers the Postgres database (<c>Database__*</c>, migrations at startup), the transactional
    /// outbox (<c>Events__*</c>, <c>Outbox__*</c>), the validated <c>HabitApi__*</c> settings and the
    /// typed <see cref="HabitClient"/>, plus the repository, queries and unit of work (all scoped).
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
        return builder;
    }

    #endregion
}
