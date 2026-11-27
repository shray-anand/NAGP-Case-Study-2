using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Security;

/// <summary>Registers the security primitives a token-issuing service needs (system design D18).</summary>
public static class SecuritySetup
{
    #region Public methods

    /// <summary>
    /// Registers <see cref="PasswordHashing"/>, the validated <see cref="SigningOptions"/> and the
    /// <see cref="TokenIssuer"/>. An invalid signing key stops startup.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddTeamPulseTokenIssuing(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<SigningOptions>().BindConfiguration(SigningOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SigningOptions>, SigningOptionsValidator>();
        services.AddSingleton<PasswordHashing>();
        services.AddSingleton<TokenIssuer>();
        return services;
    }

    #endregion
}
