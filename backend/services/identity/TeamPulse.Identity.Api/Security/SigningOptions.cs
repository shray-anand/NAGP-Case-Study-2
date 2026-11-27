using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Configuration;

namespace TeamPulse.Identity.Security;

/// <summary>
/// The token signing key (data-model.md section 7 <c>Auth__PrivateKeyPem</c>, research R3). Only
/// Identity has it. <see cref="PublicKeyPem"/> is bound from the shared <c>Auth__PublicKeyPem</c>
/// so startup can check that the two belong together.
/// </summary>
public sealed class SigningOptions
{
    public const string SectionName = AuthOptions.SectionName;

    public string PrivateKeyPem { get; set; } = string.Empty;

    public string PublicKeyPem { get; set; } = string.Empty;

    public static void Register(IServiceCollection services)
    {
        services.AddOptions<SigningOptions>().BindConfiguration(SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SigningOptions>, SigningOptionsValidator>();
    }
}

/// <summary>
/// Fails startup when the key is missing, isn't an RSA private key in PEM format, is shorter than
/// 2048 bits, or doesn't match <c>Auth__PublicKeyPem</c>. Messages name the setting, never the key.
/// </summary>
public sealed class SigningOptionsValidator : IValidateOptions<SigningOptions>
{
    private const int MinimumKeySize = 2048;
    private const string Setting = "Auth__PrivateKeyPem";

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

    // Compared as SubjectPublicKeyInfo bytes. An unreadable public key is reported by the shared
    // Auth__PublicKeyPem check, so it counts as a mismatch here only when it is readable.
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
}
