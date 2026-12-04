using Amazon.DynamoDBv2;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.DynamoDb;

/// <summary>Registers a DynamoDB store for a service (D24, research R13).</summary>
public static class DynamoStoreServiceCollectionExtensions
{
    #region Public methods

    /// <summary>
    /// Registers one store named by <typeparamref name="TMarker"/>: its settings, bound from
    /// <paramref name="sectionName"/> as named options and validated at startup (the region falls back
    /// to <c>AWS_REGION</c>); the <see cref="DynamoStore{TMarker}"/> singleton; its client, keyed by
    /// <typeparamref name="TMarker"/>; and the background warm-up read.
    /// </summary>
    /// <typeparam name="TMarker">The type that names this store.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="sectionName">The configuration section, for example <c>Progress</c>.</param>
    /// <param name="defaultTableName">The table when <c>&lt;Section&gt;__TableName</c> isn't set.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddTeamPulseDynamoStore<TMarker>(this IServiceCollection services, string sectionName, string defaultTableName)
        where TMarker : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(sectionName);
        ArgumentException.ThrowIfNullOrEmpty(defaultTableName);

        // Defaults first, so the bound section overrides them.
        services.AddOptions<DynamoStoreOptions>(sectionName)
            .Configure(options => options.TableName = defaultTableName)
            .BindConfiguration(sectionName)
            .Configure<IConfiguration>((options, configuration) => options.Region ??= configuration[DynamoStoreOptions.RegionSetting])
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<DynamoStoreOptions>, DynamoStoreOptionsValidator>());

        services.AddSingleton(provider =>
            DynamoStore<TMarker>.Create(provider.GetRequiredService<IOptionsMonitor<DynamoStoreOptions>>().Get(sectionName), sectionName));
        services.AddKeyedSingleton<IAmazonDynamoDB>(typeof(TMarker), (provider, _) => provider.GetRequiredService<DynamoStore<TMarker>>().Client);
        services.AddHostedService<DynamoStoreWarmup<TMarker>>();
        return services;
    }

    #endregion
}
