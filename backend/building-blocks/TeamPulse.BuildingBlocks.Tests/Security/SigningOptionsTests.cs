using System.Security.Cryptography;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.BuildingBlocks.Security;

namespace TeamPulse.BuildingBlocks.Tests.Security;

/// <summary>
/// <c>Auth__PrivateKeyPem</c> checks (research R3): failures name the setting and never carry key
/// material.
/// </summary>
public sealed class SigningOptionsTests
{
    #region Constants and fields

    /// <summary>The public half of the shared test key pair, the <c>Auth__PublicKeyPem</c> every case validates against.</summary>
    private static readonly string PublicKeyPem = TestTokens.Instance.PublicKeyPem;

    #endregion

    #region Properties

    /// <summary>Each way the private key can be wrong (missing, not PEM, public only, EC, too short, mismatched), with that key.</summary>
    public static TheoryData<string, string> BrokenKeys
    {
        get
        {
            using var small = RSA.Create(1024);
            using var other = RSA.Create(2048);
            using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            return new TheoryData<string, string>
            {
                { "missing", string.Empty },
                { "not_a_pem", "definitely-not-a-key" },
                { "public_key_only", PublicKeyPem },
                { "ec_key", ec.ExportPkcs8PrivateKeyPem() },
                { "rsa_1024", small.ExportPkcs8PrivateKeyPem() },
                { "does_not_match_the_public_key", other.ExportPkcs8PrivateKeyPem() },
            };
        }
    }

    #endregion

    #region Tests

    /// <summary>The PKCS#8 private key that matches the configured public key passes validation (R3).</summary>
    [Fact]
    public void The_matching_test_key_pair_passes()
    {
        var result = Validate(TestTokens.Instance.PrivateKeyPem, PublicKeyPem);

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    /// <summary>Every broken private key fails validation with a message that names <c>Auth__PrivateKeyPem</c> and holds no key material (R3).</summary>
    [Theory]
    [MemberData(nameof(BrokenKeys))]
    public void A_missing_or_invalid_private_key_fails_naming_only_the_setting(string broken, string privateKeyPem)
    {
        var result = Validate(privateKeyPem, PublicKeyPem);

        Assert.True(result.Failed, $"{broken} passed");
        Assert.Contains("Auth__PrivateKeyPem", result.FailureMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("BEGIN", result.FailureMessage, StringComparison.Ordinal);
        if (privateKeyPem.Length > 0)
        {
            Assert.DoesNotContain(privateKeyPem, result.FailureMessage, StringComparison.Ordinal);
        }
    }

    /// <summary>A valid private key from another pair fails with a message saying it does not match <c>Auth__PublicKeyPem</c>.</summary>
    [Fact]
    public void A_mismatch_says_the_keys_do_not_match()
    {
        using var other = RSA.Create(2048);

        var result = Validate(other.ExportPkcs8PrivateKeyPem(), PublicKeyPem);

        Assert.Contains("does not match Auth__PublicKeyPem", result.FailureMessage, StringComparison.Ordinal);
    }

    /// <summary>A PKCS#1 (<c>BEGIN RSA PRIVATE KEY</c>) private key is accepted as well as PKCS#8.</summary>
    [Fact]
    public void A_traditional_rsa_private_key_pem_is_accepted()
    {
        using var rsa = RSA.Create(2048);

        var result = Validate(rsa.ExportRSAPrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    #endregion

    #region Private methods

    /// <summary>Runs the signing options validator on a private and public key pair.</summary>
    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(string privateKeyPem, string publicKeyPem) =>
        new SigningOptionsValidator().Validate(null, new SigningOptions { PrivateKeyPem = privateKeyPem, PublicKeyPem = publicKeyPem });

    #endregion
}
