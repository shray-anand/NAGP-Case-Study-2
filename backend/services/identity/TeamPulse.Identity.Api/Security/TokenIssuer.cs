using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Configuration;

namespace TeamPulse.Identity.Security;

/// <summary>The <c>Session</c> response of sign-in and registration (FR-015).</summary>
public sealed record SessionResponse(string AccessToken, string TokenType, DateTimeOffset ExpiresAt);

/// <summary>
/// Issues RS256 access tokens (research R3, data-model.md section 4 <c>Session</c>). Every other
/// service validates them with the public key alone.
/// </summary>
public sealed class TokenIssuer : IDisposable
{
    /// <summary>Fixed by system design section 5, so a constant rather than configuration.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(60);

    private readonly RSA _rsa;
    private readonly SigningCredentials _credentials;
    private readonly JsonWebTokenHandler _handler = new();
    private readonly AuthOptions _auth;
    private readonly TimeProvider _time;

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

    /// <summary>
    /// A session for the account's current state. <paramref name="managedTeamId"/> is issued only
    /// to managers. Claims are read at issue time only, so a later change reaches the user at their
    /// next sign-in (FR-024).
    /// </summary>
    public SessionResponse Issue(Guid userId, string role, Guid teamId, Guid? managedTeamId)
    {
        // Whole seconds, so expiresAt equals the token's exp exactly.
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

        return new SessionResponse(token, "Bearer", expiresAt);
    }

    public void Dispose() => _rsa.Dispose();
}
