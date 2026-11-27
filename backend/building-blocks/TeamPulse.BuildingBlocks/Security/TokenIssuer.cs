using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Configuration;

namespace TeamPulse.BuildingBlocks.Security;

/// <summary>
/// Issues RS256 access tokens (specs/002-identity research R3, data-model.md section 4
/// <c>Session</c>). Every service validates them with the public key alone (system design D5).
/// </summary>
public sealed class TokenIssuer : IDisposable
{
    #region Constants and fields

    /// <summary>Fixed by system design section 5, so a constant rather than configuration.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(60);

    /// <summary>The private key, owned for the issuer's lifetime.</summary>
    private readonly RSA _rsa;

    /// <summary>RS256 credentials over <see cref="_rsa"/>.</summary>
    private readonly SigningCredentials _credentials;

    /// <summary>Writes the compact JWT.</summary>
    private readonly JsonWebTokenHandler _handler = new();

    /// <summary>The issuer and audience every service expects.</summary>
    private readonly AuthOptions _auth;

    /// <summary>The clock for <c>iat</c>, <c>nbf</c> and <c>exp</c>.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Loads the private key. The options were validated at startup.</summary>
    /// <param name="signing">The private key settings.</param>
    /// <param name="auth">The issuer and audience.</param>
    /// <param name="time">The clock.</param>
    public TokenIssuer(IOptions<SigningOptions> signing, IOptions<AuthOptions> auth, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(signing);
        ArgumentNullException.ThrowIfNull(auth);
        _auth = auth.Value;
        _time = time;
        _rsa = RSA.Create();
        _rsa.ImportFromPem(signing.Value.PrivateKeyPem);
        var key = new RsaSecurityKey(_rsa)
        {
            // A private factory ties cached signature providers to this key (slice 2 research R18).
            CryptoProviderFactory = new CryptoProviderFactory(),
        };
        _credentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256);
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Issues a token for an account's current state. Claims are read at issue time only, so a
    /// later change reaches the user at their next sign-in (specs/002-identity FR-024).
    /// </summary>
    /// <param name="userId">The <c>sub</c> claim.</param>
    /// <param name="role">The <c>role</c> claim: one of <see cref="Roles.All"/>.</param>
    /// <param name="teamId">The <c>team_id</c> claim.</param>
    /// <param name="managedTeamId">The <c>managed_team_id</c> claim, issued to managers only.</param>
    /// <returns>The signed token and its expiry.</returns>
    public IssuedToken Issue(Guid userId, string role, Guid teamId, Guid? managedTeamId)
    {
        // Whole seconds, so ExpiresAt equals the token's exp exactly.
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(_time.GetUtcNow().ToUnixTimeSeconds());
        var expiresAt = issuedAt + Lifetime;

        var claims = new Dictionary<string, object>
        {
            [TeamPulseClaims.Subject] = userId.ToString(),
            [TeamPulseClaims.Role] = role,
            [TeamPulseClaims.TeamId] = teamId.ToString(),
        };
        if (role == Roles.Manager && managedTeamId is { } managed)
        {
            claims[TeamPulseClaims.ManagedTeamId] = managed.ToString();
        }

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _auth.Issuer,
            Audience = _auth.Audience,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Claims = claims,
            SigningCredentials = _credentials,
        });

        return new IssuedToken(token, expiresAt);
    }

    /// <summary>Releases the private key.</summary>
    public void Dispose() => _rsa.Dispose();

    #endregion
}
