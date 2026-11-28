using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>Registers a service's transactional outbox and its publisher (D20, research R3 to R5).</summary>
public static class OutboxSetup
{
    #region Public methods

    /// <summary>
    /// Registers the validated <see cref="EventsOptions"/> and <see cref="OutboxOptions"/>, the scoped
    /// <see cref="IOutbox"/> over <typeparamref name="TContext"/>, the <see cref="OutboxSignal"/>,
    /// the <see cref="EventBridgeBusClient"/> and the <see cref="OutboxPublisher{TContext}"/>. Call it after
    /// <c>AddTeamPulsePostgres</c>, so the database is migrated before the publisher starts, and map
    /// the table with <see cref="OutboxModelBuilderExtensions.AddTeamPulseOutbox"/>.
    /// </summary>
    /// <typeparam name="TContext">The service's database, which maps the outbox table.</typeparam>
    /// <param name="builder">The application builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static WebApplicationBuilder AddTeamPulseOutbox<TContext>(this WebApplicationBuilder builder)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;
        services.AddOptions<EventsOptions>()
            .BindConfiguration(EventsOptions.SectionName)
            .Configure<IConfiguration>((options, configuration) => options.Region ??= configuration[EventsOptions.RegionSetting])
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<EventsOptions>, EventsOptionsValidator>();
        services.AddOptions<OutboxOptions>().BindConfiguration(OutboxOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<OutboxOptions>, OutboxOptionsValidator>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<OutboxSignal>();
        services.AddScoped<IOutbox>(provider =>
            new Outbox(provider.GetRequiredService<TContext>(), provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IEventBusClient, EventBridgeBusClient>();

        // Registered after the database initializer, which finishes migrating before this starts.
        services.AddHostedService<OutboxPublisher<TContext>>();
        return builder;
    }

    #endregion
}
