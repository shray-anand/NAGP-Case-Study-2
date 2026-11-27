using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Security;

/// <summary>
/// Fails startup when the key is missing, isn't an RSA private key in PEM format, is shorter than
/// 2048 bits, or doesn't match <c>Auth__PublicKeyPem</c>. Messages name the setting, never the key.
/// </summary>
public sealed class SigningOptionsValidator : IValidateOptions<SigningOptions>
{
    #region Constants and fields

    /// <summary>The smallest accepted RSA key size, in bits.</summary>
    private const int MinimumKeySize = 2048;

    /// <summary>The setting named in every failure message.</summary>
    private const string Setting = "Auth__PrivateKeyPem";

    #endregion

    #region Public methods

    /// <summary>Validates the signing key.</summary>
    /// <param name="name">The options name, unused: there is one signing key.</param>
    /// <param name="options">The bound options.</param>
    /// <returns>Success, or one failure that names the setting.</returns>
    public ValidateOptionsResult Validate(string? name, SigningOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.PrivateKeyPem))
        {
            return ValidateOptionsResult.Fail($"{Setting} is required.");
        }

        using var rsa = RSA.Create();
        try
        {
            rsa.ImportFromPem(options.PrivateKeyPem);
            // A public key imports too; only a private key can export its private parameters.
            rsa.ExportParameters(includePrivateParameters: true);
        }
        catch (Exception e) when (e is ArgumentException or CryptographicException)
        {
            return ValidateOptionsResult.Fail($"{Setting} is not an RSA private key in PEM format.");
        }

        if (rsa.KeySize < MinimumKeySize)
        {
            return ValidateOptionsResult.Fail($"{Setting} must be an RSA key of at least {MinimumKeySize} bits.");
        }

        if (!MatchesPublicKey(rsa, options.PublicKeyPem))
        {
            return ValidateOptionsResult.Fail($"{Setting} does not match Auth__PublicKeyPem.");
        }

        return ValidateOptionsResult.Success;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Compares the keys as SubjectPublicKeyInfo bytes. An unreadable public key is reported by the
    /// shared <c>Auth__PublicKeyPem</c> check, so it counts as a mismatch here only when readable.
    /// </summary>
    private static bool MatchesPublicKey(RSA privateKey, string publicKeyPem)
    {
        using var publicKey = RSA.Create();
        try
        {
            publicKey.ImportFromPem(publicKeyPem);
        }
        catch (Exception e) when (e is ArgumentException or CryptographicException)
        {
            return true;
        }

        return privateKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(publicKey.ExportSubjectPublicKeyInfo());
    }

    #endregion
}
