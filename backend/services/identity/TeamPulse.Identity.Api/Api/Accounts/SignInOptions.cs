using System.ComponentModel.DataAnnotations;

namespace TeamPulse.Identity.Api.Accounts;

/// <summary>
/// Sign-in settings (data-model.md section 7 <c>SignIn__TrustedProxyHops</c>, research R7): how
/// many proxies append to <c>X-Forwarded-For</c> in front of the service. 1 locally (nginx), 2 in
/// AWS (CloudFront, then the ALB).
/// </summary>
public sealed class SignInOptions
{
    #region Constants and fields

    /// <summary>The configuration section.</summary>
    public const string SectionName = "SignIn";

    #endregion

    #region Properties

    /// <summary>Proxies that append to <c>X-Forwarded-For</c>: 1 to 5.</summary>
    [Range(1, 5, ErrorMessage = "SignIn__TrustedProxyHops must be an integer from 1 to 5.")]
    public int TrustedProxyHops { get; set; } = 1;

    #endregion

    #region Public methods

    /// <summary>Binds and validates the options; an invalid value stops startup.</summary>
    /// <param name="services">The service collection.</param>
    public static void Register(IServiceCollection services) =>
        services.AddOptions<SignInOptions>().BindConfiguration(SectionName).ValidateDataAnnotations().ValidateOnStart();

    #endregion
}
