using System.ComponentModel.DataAnnotations;

namespace TeamPulse.BuildingBlocks.Configuration;

/// <summary>
/// Token validation settings (data-model.md section 9 <c>ConfigurationSetting</c>): required for
/// every service with a public route. Validation messages name the setting, never its value
/// (FR-021).
/// </summary>
public sealed class AuthOptions
{
    #region Constants and fields

    /// <summary>The configuration section, bound from <c>Auth__*</c> environment variables.</summary>
    public const string SectionName = "Auth";

    #endregion

    #region Properties

    /// <summary>The <c>iss</c> value every token must carry.</summary>
    [Required(ErrorMessage = "Auth__Issuer is required.")]
    public string Issuer { get; set; } = string.Empty;

    /// <summary>The <c>aud</c> value every token must carry.</summary>
    [Required(ErrorMessage = "Auth__Audience is required.")]
    public string Audience { get; set; } = string.Empty;

    /// <summary>The RSA public key tokens are validated with; there is no JWKS fetch (system design D5).</summary>
    [Required(ErrorMessage = "Auth__PublicKeyPem is required.")]
    public string PublicKeyPem { get; set; } = string.Empty;

    #endregion
}
