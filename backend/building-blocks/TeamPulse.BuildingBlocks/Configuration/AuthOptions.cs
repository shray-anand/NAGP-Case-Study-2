using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Configuration;

/// <summary>
/// Token validation settings (data-model.md section 9 <c>ConfigurationSetting</c>): required for
/// every service with a public route. Validation messages name the setting, never its value
/// (FR-021).
/// </summary>
public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    [Required(ErrorMessage = "Auth__Issuer is required.")]
    public string Issuer { get; set; } = string.Empty;

    [Required(ErrorMessage = "Auth__Audience is required.")]
    public string Audience { get; set; } = string.Empty;

    [Required(ErrorMessage = "Auth__PublicKeyPem is required.")]
    public string PublicKeyPem { get; set; } = string.Empty;
}

/// <summary>Checks that <c>Auth__PublicKeyPem</c> is an RSA key of at least 2048 bits.</summary>
internal sealed class AuthOptionsValidator : IValidateOptions<AuthOptions>
{
    private const int MinimumKeySize = 2048;

    public ValidateOptionsResult Validate(string? name, AuthOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.PublicKeyPem))
        {
            // Reported by the [Required] check.
            return ValidateOptionsResult.Skip;
        }

        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(options.PublicKeyPem);
            return rsa.KeySize < MinimumKeySize
                ? ValidateOptionsResult.Fail($"Auth__PublicKeyPem must be an RSA key of at least {MinimumKeySize} bits.")
                : ValidateOptionsResult.Success;
        }
        catch (Exception e) when (e is ArgumentException or CryptographicException)
        {
            return ValidateOptionsResult.Fail("Auth__PublicKeyPem is not an RSA public key in PEM format.");
        }
    }
}
