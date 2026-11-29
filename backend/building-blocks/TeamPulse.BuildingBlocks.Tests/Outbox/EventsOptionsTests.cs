using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Persistence.Outbox;

namespace TeamPulse.BuildingBlocks.Tests.Outbox;

/// <summary>
/// The <c>Events__*</c>, <c>AWS_REGION</c> and <c>Outbox__*</c> rules
/// (specs/003-habits-activity-logging data-model.md section 7).
/// </summary>
public sealed class EventsOptionsTests
{
    #region Tests

    /// <summary>With only a region set, the defaults apply and pass: bus <c>teampulse</c>, poll 2000 ms, backoff cap 30000 ms.</summary>
    [Fact]
    public void Defaults_apply()
    {
        using var provider = Build(new Dictionary<string, string?> { ["AWS_REGION"] = "eu-west-1" });

        var events = provider.GetRequiredService<IOptions<EventsOptions>>().Value;
        var outbox = provider.GetRequiredService<IOptions<OutboxOptions>>().Value;

        Assert.Equal("teampulse", events.BusName);
        Assert.Null(events.ServiceUrl);
        Assert.Equal("eu-west-1", events.Region);
        Assert.Equal(2000, outbox.PollIntervalMs);
        Assert.Equal(30000, outbox.MaxBackoffMs);
    }

    /// <summary>Each invalid <c>Events__*</c> value fails with the setting's name and never the value.</summary>
    /// <param name="busName">The bus name.</param>
    /// <param name="serviceUrl">The local endpoint.</param>
    /// <param name="setting">The setting the failure must name.</param>
    [Theory]
    [InlineData(" ", null, "Events__BusName")]
    [InlineData("teampulse", "relative/path-xyz", "Events__ServiceUrl")]
    [InlineData("teampulse", "ftp://dispatcher-xyz:8080", "Events__ServiceUrl")]
    public void Invalid_events_settings_fail_naming_the_setting(string busName, string? serviceUrl, string setting)
    {
        var options = new EventsOptions { BusName = busName, ServiceUrl = serviceUrl, Region = "us-east-1" };

        var result = new EventsOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        var message = Assert.Single(result.Failures!);
        Assert.Contains(setting, message, StringComparison.Ordinal);
        Assert.DoesNotContain("xyz", message, StringComparison.Ordinal);
    }

    /// <summary>Without a local endpoint, a missing region fails at startup, naming <c>AWS_REGION</c>.</summary>
    [Fact]
    public void A_missing_region_fails_without_a_local_endpoint()
    {
        var result = new EventsOptionsValidator().Validate(null, new EventsOptions());

        Assert.True(result.Failed);
        Assert.Contains("AWS_REGION", Assert.Single(result.Failures!), StringComparison.Ordinal);
    }

    /// <summary>With a local endpoint, no region is needed: the client signs nothing.</summary>
    [Fact]
    public void A_missing_region_passes_with_a_local_endpoint()
    {
        var result = new EventsOptionsValidator().Validate(null, new EventsOptions { ServiceUrl = "http://event-dispatcher:8080" });

        Assert.True(result.Succeeded);
    }

    /// <summary>Each out-of-range <c>Outbox__*</c> value fails with the setting's name and never the value.</summary>
    /// <param name="pollIntervalMs">The poll interval.</param>
    /// <param name="maxBackoffMs">The backoff cap.</param>
    /// <param name="setting">The setting the failure must name.</param>
    [Theory]
    [InlineData(99, 30000, "Outbox__PollIntervalMs")]
    [InlineData(60001, 30000, "Outbox__PollIntervalMs")]
    [InlineData(2000, 999, "Outbox__MaxBackoffMs")]
    [InlineData(2000, 300001, "Outbox__MaxBackoffMs")]
    public void Out_of_range_outbox_settings_fail_naming_the_setting(int pollIntervalMs, int maxBackoffMs, string setting)
    {
        var options = new OutboxOptions { PollIntervalMs = pollIntervalMs, MaxBackoffMs = maxBackoffMs };

        var result = new OutboxOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        var message = Assert.Single(result.Failures!);
        Assert.Contains(setting, message, StringComparison.Ordinal);
        var offending = setting == "Outbox__PollIntervalMs" ? pollIntervalMs : maxBackoffMs;
        Assert.DoesNotContain(offending.ToString(System.Globalization.CultureInfo.InvariantCulture), message, StringComparison.Ordinal);
    }

    /// <summary>The range ends themselves are allowed.</summary>
    /// <param name="pollIntervalMs">The poll interval.</param>
    /// <param name="maxBackoffMs">The backoff cap.</param>
    [Theory]
    [InlineData(100, 1000)]
    [InlineData(60000, 300000)]
    public void Range_ends_pass(int pollIntervalMs, int maxBackoffMs)
    {
        var result = new OutboxOptionsValidator().Validate(null, new OutboxOptions { PollIntervalMs = pollIntervalMs, MaxBackoffMs = maxBackoffMs });

        Assert.True(result.Succeeded);
    }

    #endregion

    #region Private methods

    /// <summary>The services <c>AddTeamPulseOutbox</c> registers, over <paramref name="settings"/>.</summary>
    private static ServiceProvider Build(Dictionary<string, string?> settings)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddSingleton<IConfiguration>(builder.Configuration);
        builder.Services.AddSingleton(new TeamPulseServiceDescriptor("test", null));
        builder.AddTeamPulseOutbox<OutboxTestContext>();
        return builder.Services.BuildServiceProvider();
    }

    #endregion
}
