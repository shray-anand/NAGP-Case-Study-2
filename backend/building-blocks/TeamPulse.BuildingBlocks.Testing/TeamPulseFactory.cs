using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// Hosts a TeamPulse service in memory with the test Auth settings (issuer, audience and the
/// <see cref="TestTokens"/> public key), and captures its logs. Every service test uses it.
/// </summary>
/// <typeparam name="TProgram">The service's entry point.</typeparam>
public class TeamPulseFactory<TProgram> : WebApplicationFactory<TProgram>
    where TProgram : class
{
    #region Constants and fields

    /// <summary>The configuration the service starts with: the <see cref="TestTokens"/> Auth settings, less any omitted one.</summary>
    private readonly Dictionary<string, string?> _settings;

    #endregion

    #region Constructors

    /// <summary>A factory whose service gets every test Auth setting.</summary>
    public TeamPulseFactory()
        : this(omittedSetting: null)
    {
    }

    /// <summary>A factory whose service gets every test Auth setting except <paramref name="omittedSetting"/>.</summary>
    private TeamPulseFactory(string? omittedSetting)
    {
        _settings = new Dictionary<string, string?>(TestTokens.Instance.AuthSettings);
        if (omittedSetting is not null)
        {
            _settings.Remove(omittedSetting);
        }
    }

    #endregion

    #region Properties

    /// <summary>Every log call the service made.</summary>
    public CapturingLoggerProvider Logs { get; } = new();

    #endregion

    #region Public methods

    /// <summary>A factory whose service is missing one setting, for fail-fast checks.</summary>
    /// <param name="key">The configuration key, for example <c>Auth:PublicKeyPem</c>.</param>
    /// <returns>A new factory; touching its <c>Services</c> starts the service and should fail.</returns>
    public static TeamPulseFactory<TProgram> WithoutSetting(string key) => new(key);

    #endregion

    #region Protected methods

    /// <summary>Adds the test settings to the service's configuration and routes its logs to <see cref="Logs"/>.</summary>
    /// <param name="builder">The service's web host builder.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(_settings));
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
    }

    /// <summary>Disposes the log provider along with the host.</summary>
    /// <param name="disposing"><c>true</c> when called from <c>Dispose</c>, not from a finalizer.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Logs.Dispose();
        }

        base.Dispose(disposing);
    }

    #endregion
}
