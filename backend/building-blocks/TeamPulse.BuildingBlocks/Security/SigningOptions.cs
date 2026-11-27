using TeamPulse.BuildingBlocks.Configuration;

namespace TeamPulse.BuildingBlocks.Security;

/// <summary>
/// The token signing key (<c>Auth__PrivateKeyPem</c>, specs/002-identity research R3). Only the
/// token issuer (Identity) is given it. <see cref="PublicKeyPem"/> is bound from the shared
/// <c>Auth__PublicKeyPem</c>, so startup can check that the two belong together.
/// </summary>
public sealed class SigningOptions
{
    #region Constants and fields

    /// <summary>The configuration section, shared with <see cref="AuthOptions"/>.</summary>
    public const string SectionName = AuthOptions.SectionName;

    #endregion

    #region Properties

    /// <summary>The RSA private key in PEM format.</summary>
    public string PrivateKeyPem { get; set; } = string.Empty;

    /// <summary>The RSA public key every service validates tokens with.</summary>
    public string PublicKeyPem { get; set; } = string.Empty;

    #endregion
}
