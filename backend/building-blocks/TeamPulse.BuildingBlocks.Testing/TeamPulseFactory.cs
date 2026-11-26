using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// Hosts a TeamPulse service in memory with the test Auth settings (issuer, audience and the
/// <see cref="TestTokens"/> public key), and captures its logs. Every service test uses it.
/// </summary>
public class TeamPulseFactory<TProgram> : WebApplicationFactory<TProgram>
    where TProgram : class
{
    private readonly Dictionary<string, string?> _settings;

    public TeamPulseFactory()
        : this(omittedSetting: null)
    {
    }

    private TeamPulseFactory(string? omittedSetting)
    {
        _settings = new Dictionary<string, string?>(TestTokens.Instance.AuthSettings);
        if (omittedSetting is not null)
        {
            _settings.Remove(omittedSetting);
        }
    }

    /// <summary>Every log call the service made.</summary>
    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>A factory whose service is missing one setting, for fail-fast checks.</summary>
    /// <param name="key">The configuration key, for example <c>Auth:PublicKeyPem</c>.</param>
    public static TeamPulseFactory<TProgram> WithoutSetting(string key) => new(key);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(_settings));
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Logs.Dispose();
        }

        base.Dispose(disposing);
    }
}
