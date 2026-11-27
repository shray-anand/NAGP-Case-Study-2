using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Configuration;

/// <summary>Checks that <c>Auth__PublicKeyPem</c> is an RSA key of at least 2048 bits.</summary>
internal sealed class AuthOptionsValidator : IValidateOptions<AuthOptions>
{
    #region Constants and fields

    /// <summary>The smallest accepted RSA key size, in bits.</summary>
    private const int MinimumKeySize = 2048;

    #endregion

    #region Public methods

    /// <summary>Validates the public key, leaving a missing one to the <c>[Required]</c> check.</summary>
    /// <param name="name">The options name, unused: there is one set of auth settings.</param>
    /// <param name="options">The bound options.</param>
    /// <returns>Success, skip when the key is missing, or one failure that names the setting.</returns>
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

    #endregion
}
