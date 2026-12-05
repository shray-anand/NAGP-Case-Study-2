using Amazon;
using Amazon.CloudWatchLogs;
using Amazon.SQS;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OpenTelemetry.Trace;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Handlers;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification;

/// <summary>
/// Registers the Notification worker (D16: event handlers, no domain layer, no public API): the
/// validated settings, the store, the sink chosen by <c>NotificationLog__Target</c>, the delivery
/// claims, the dispatcher with every registered <see cref="IEventHandler"/>, and the queue consumer.
/// </summary>
public static class WorkerSetup
{
    #region Public methods

    /// <summary>Registers the worker's services.</summary>
    /// <param name="builder">The application builder, after <c>AddTeamPulseDefaults</c>.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static WebApplicationBuilder AddNotificationWorker(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var services = builder.Services;
        services.TryAddSingleton(TimeProvider.System);

        services.AddOptions<QueueOptions>()
            .BindConfiguration(QueueOptions.SectionName)
            .Configure<IConfiguration>((options, configuration) => options.Region ??= configuration[QueueOptions.RegionSetting])
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<QueueOptions>, QueueOptionsValidator>();

        services.AddOptions<NotificationLogOptions>()
            .BindConfiguration(NotificationLogOptions.SectionName)
            .Configure<IConfiguration>((options, configuration) =>
                options.OtlpEndpoint ??= configuration[NotificationLogOptions.OtlpEndpointSetting])
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<NotificationLogOptions>, NotificationLogOptionsValidator>();

        services.AddTeamPulseDynamoStore<NotificationStoreMarker>(NotificationStoreMarker.SectionName, NotificationStoreMarker.DefaultTableName);

        services.AddSingleton<IAmazonSQS>(provider => QueueClientFactory.Create(provider.GetRequiredService<IOptions<QueueOptions>>().Value));
        services.AddSingleton(provider => new DeadLetterSender(
            provider.GetRequiredService<IAmazonSQS>(), provider.GetRequiredService<IOptions<QueueOptions>>().Value));
        services.AddSingleton<INotificationSink>(CreateSink);
        services.AddSingleton<DeliveryClaims>();
        services.AddSingleton<MilestoneRecords>();
        services.AddSingleton<NotificationDeliverer>();
        services.AddSingleton<HabitRecords>();
        services.AddSingleton<LoggedDays>();
        services.AddSingleton<Participants>();

        // One handler per accepted (source, detail-type) pair (data-model.md section 9).
        services.AddSingleton<IEventHandler, HabitCreatedHandler>();
        services.AddSingleton<IEventHandler, HabitClosedHandler>();
        services.AddSingleton<IEventHandler, ActivityLoggedHandler>();
        services.AddSingleton<IEventHandler, ReminderDueHandler>();
        services.AddSingleton<IEventHandler, StreakUpdatedHandler>();
        services.AddSingleton<IEventHandler, BadgeAwardedHandler>();
        services.AddSingleton<IEventHandler, ChallengeJoinedHandler>();
        services.AddSingleton<IEventHandler, ChallengeProgressUpdatedHandler>();
        services.AddSingleton<MessageDispatcher>();
        services.AddHostedService<QueueConsumer>();

        services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSource(NotificationTelemetry.SourceName));
        return builder;
    }

    #endregion

    #region Private methods

    /// <summary>The sink for <c>NotificationLog__Target</c>: a dedicated OTLP stream, or <c>PutLogEvents</c> to a log group.</summary>
    private static INotificationSink CreateSink(IServiceProvider provider)
    {
        var options = provider.GetRequiredService<IOptions<NotificationLogOptions>>().Value;
        var time = provider.GetRequiredService<TimeProvider>();
        if (options.Target == NotificationLogOptions.CloudWatchTarget)
        {
            var region = provider.GetRequiredService<IConfiguration>()[QueueOptions.RegionSetting];
            var client = string.IsNullOrWhiteSpace(region)
                ? new AmazonCloudWatchLogsClient()
                : new AmazonCloudWatchLogsClient(RegionEndpoint.GetBySystemName(region));
            return new CloudWatchNotificationSink(client, options, time);
        }

        return new OtlpNotificationSink(options, time);
    }

    #endregion
}
