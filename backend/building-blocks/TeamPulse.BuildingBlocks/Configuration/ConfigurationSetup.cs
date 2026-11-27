using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Configuration;

/// <summary>
/// Restricts configuration to the environment and secret files, and registers the shared auth
/// settings (data-model.md section 9), so no setting can be baked into an image.
/// </summary>
internal static class ConfigurationSetup
{
    #region Constants and fields

    /// <summary>
    /// Where secrets-init places this service's secret files locally (research R7). The folder
    /// doesn't exist in ECS, where the optional provider then does nothing.
    /// </summary>
    public const string SecretsDirectory = "/run/secrets/teampulse";

    #endregion

    #region Public methods

    /// <summary>
    /// Configuration comes from the environment only: no appsettings.json and no command line
    /// (data-model.md section 9). Locally, secret files are read with the key-per-file provider,
    /// where each file name is the setting name (for example <c>Auth__PublicKeyPem</c>).
    /// </summary>
    /// <param name="configuration">The host's configuration, whose other sources are removed.</param>
    public static void UseEnvironmentOnly(ConfigurationManager configuration)
    {
        var sources = configuration.Sources;
        for (var i = sources.Count - 1; i >= 0; i--)
        {
            if (sources[i] is not (EnvironmentVariablesConfigurationSource or MemoryConfigurationSource))
            {
                sources.RemoveAt(i);
            }
        }

        configuration.AddKeyPerFile(SecretsDirectory, optional: true);
    }

    /// <summary>Binds and validates <see cref="AuthOptions"/>; an invalid value stops startup.</summary>
    /// <param name="services">The service collection.</param>
    public static void AddAuthOptions(IServiceCollection services)
    {
        services.AddOptions<AuthOptions>()
            .BindConfiguration(AuthOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AuthOptions>, AuthOptionsValidator>();
    }

    #endregion
}
