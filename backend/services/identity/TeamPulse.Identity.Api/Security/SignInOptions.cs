using System.ComponentModel.DataAnnotations;

namespace TeamPulse.Identity.Security;

/// <summary>
/// Sign-in settings (data-model.md section 7 <c>SignIn__TrustedProxyHops</c>, research R7): how
/// many proxies append to <c>X-Forwarded-For</c> in front of the service. 1 locally (nginx), 2 in
/// AWS (CloudFront, then the ALB).
/// </summary>
public sealed class SignInOptions
{
    public const string SectionName = "SignIn";

    [Range(1, 5, ErrorMessage = "SignIn__TrustedProxyHops must be an integer from 1 to 5.")]
    public int TrustedProxyHops { get; set; } = 1;

    public static void Register(IServiceCollection services) =>
        services.AddOptions<SignInOptions>().BindConfiguration(SectionName).ValidateDataAnnotations().ValidateOnStart();
}
