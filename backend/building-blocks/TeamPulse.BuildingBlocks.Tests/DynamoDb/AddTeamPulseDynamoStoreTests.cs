using Amazon.DynamoDBv2;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.DynamoDb;

namespace TeamPulse.BuildingBlocks.Tests.DynamoDb;

/// <summary>
/// <c>AddTeamPulseDynamoStore</c> (research R13): two stores under different sections each get their
/// own settings and client, defaults apply when a setting is absent, the region falls back to
/// <c>AWS_REGION</c>, and invalid settings fail when the options are read.
/// </summary>
public sealed class AddTeamPulseDynamoStoreTests
{
    #region Tests

    /// <summary>Two stores resolve to their own options, tables and clients.</summary>
    [Fact]
    public void Two_stores_resolve_to_their_own_options_and_clients()
    {
        using var provider = Build(new Dictionary<string, string?>
        {
            ["Streaks:ServiceUrl"] = "http://dynamodb-local:8000",
            ["Streaks:TimeoutMs"] = "5000",
            ["Progress:ServiceUrl"] = "http://other-local:8000",
            ["Progress:TableName"] = "custom-progress",
        });

        var streaks = provider.GetRequiredService<DynamoStore<StreakMarker>>();
        var progress = provider.GetRequiredService<DynamoStore<ProgressMarker>>();

        Assert.Equal("Streaks", streaks.SectionName);
        Assert.Equal("tracking-streaks", streaks.TableName);
        Assert.Equal(5000, streaks.Options.TimeoutMs);
        Assert.Equal("Progress", progress.SectionName);
        Assert.Equal("custom-progress", progress.TableName);
        Assert.Equal(DynamoStoreOptions.DefaultTimeoutMs, progress.Options.TimeoutMs);
        Assert.NotSame(streaks.Client, progress.Client);
        Assert.Same(streaks.Client, provider.GetRequiredKeyedService<IAmazonDynamoDB>(typeof(StreakMarker)));
        Assert.Same(progress.Client, provider.GetRequiredKeyedService<IAmazonDynamoDB>(typeof(ProgressMarker)));
    }

    /// <summary>Without an endpoint the region comes from <c>AWS_REGION</c>.</summary>
    [Fact]
    public void The_region_falls_back_to_AWS_REGION()
    {
        using var provider = Build(new Dictionary<string, string?> { ["AWS_REGION"] = "eu-west-1" });

        var options = provider.GetRequiredService<IOptionsMonitor<DynamoStoreOptions>>().Get("Progress");

        Assert.Equal("eu-west-1", options.Region);
        Assert.Equal("challenge-progress", options.TableName);
    }

    /// <summary>Invalid settings fail when read, naming the section's setting.</summary>
    [Fact]
    public void Invalid_settings_fail_naming_the_setting()
    {
        using var provider = Build(new Dictionary<string, string?>
        {
            ["Streaks:ServiceUrl"] = "http://dynamodb-local:8000",
            ["Progress:ServiceUrl"] = "http://dynamodb-local:8000",
            ["Progress:TimeoutMs"] = "50",
        });

        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<DynamoStoreOptions>>().Get("Progress"));

        Assert.Contains("Progress__TimeoutMs must be between 200 and 10000.", error.Failures);
    }

    /// <summary>Each store registers its own warm-up.</summary>
    [Fact]
    public void Each_store_registers_a_warmup()
    {
        using var provider = Build(new Dictionary<string, string?> { ["AWS_REGION"] = "eu-west-1" });

        var hosted = provider.GetServices<IHostedService>().ToList();

        Assert.Contains(hosted, s => s is DynamoStoreWarmup<StreakMarker>);
        Assert.Contains(hosted, s => s is DynamoStoreWarmup<ProgressMarker>);
    }

    #endregion

    #region Private methods

    /// <summary>A provider with both stores registered over <paramref name="settings"/>.</summary>
    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddTeamPulseDynamoStore<StreakMarker>("Streaks", "tracking-streaks");
        services.AddTeamPulseDynamoStore<ProgressMarker>("Progress", "challenge-progress");
        return services.BuildServiceProvider();
    }

    #endregion

    #region Nested types

    /// <summary>Names the first test store.</summary>
    public sealed class StreakMarker;

    /// <summary>Names the second test store.</summary>
    public sealed class ProgressMarker;

    #endregion
}
