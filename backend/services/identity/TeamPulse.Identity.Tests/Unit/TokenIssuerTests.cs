using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TeamPulse.BuildingBlocks.Configuration;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Identity.Security;

namespace TeamPulse.Identity.Tests.Unit;

/// <summary>The issued token (data-model.md section 4 <c>Session</c>, research R3).</summary>
public sealed class TokenIssuerTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 10, 15, 30, 456, TimeSpan.Zero);

    private readonly TokenIssuer _issuer = new(
        Options.Create(new SigningOptions { PrivateKeyPem = TestTokens.Instance.PrivateKeyPem, PublicKeyPem = TestTokens.Instance.PublicKeyPem }),
        Options.Create(new AuthOptions { Issuer = TestTokens.Issuer, Audience = TestTokens.Audience, PublicKeyPem = TestTokens.Instance.PublicKeyPem }),
        new FixedTimeProvider(Now));

    [Fact]
    public void The_token_is_rs256_and_carries_the_session_claims()
    {
        var userId = Guid.CreateVersion7();
        var teamId = Guid.CreateVersion7();

        var session = _issuer.Issue(userId, "employee", teamId, managedTeamId: null);
        var token = new JsonWebToken(session.AccessToken);

        Assert.Equal("RS256", token.Alg);
        Assert.Equal(userId.ToString(), token.GetClaim("sub").Value);
        Assert.Equal("employee", token.GetClaim("role").Value);
        Assert.Equal(teamId.ToString(), token.GetClaim("team_id").Value);
        Assert.False(token.TryGetClaim("managed_team_id", out _));
        Assert.Equal(TestTokens.Issuer, token.Issuer);
        Assert.Equal([TestTokens.Audience], token.Audiences);
    }

    [Fact]
    public void A_manager_token_carries_the_managed_team()
    {
        var managed = Guid.CreateVersion7();

        var session = _issuer.Issue(Guid.CreateVersion7(), "manager", Guid.CreateVersion7(), managed);

        Assert.Equal(managed.ToString(), new JsonWebToken(session.AccessToken).GetClaim("managed_team_id").Value);
    }

    [Fact]
    public void A_managed_team_is_never_issued_to_a_non_manager()
    {
        var session = _issuer.Issue(Guid.CreateVersion7(), "admin", Guid.CreateVersion7(), Guid.CreateVersion7());

        Assert.False(new JsonWebToken(session.AccessToken).TryGetClaim("managed_team_id", out _));
    }

    [Fact]
    public void Issued_at_and_not_before_are_now_and_expiry_is_60_minutes_later()
    {
        var session = _issuer.Issue(Guid.CreateVersion7(), "employee", Guid.CreateVersion7(), null);
        var token = new JsonWebToken(session.AccessToken);

        var iat = long.Parse(token.GetClaim("iat").Value, System.Globalization.CultureInfo.InvariantCulture);
        var nbf = long.Parse(token.GetClaim("nbf").Value, System.Globalization.CultureInfo.InvariantCulture);
        var exp = long.Parse(token.GetClaim("exp").Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(Now.ToUnixTimeSeconds(), iat);
        Assert.Equal(iat, nbf);
        Assert.Equal(iat + 3600, exp);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(exp), session.ExpiresAt);
        Assert.Equal("Bearer", session.TokenType);
    }

    [Fact]
    public async Task The_token_validates_with_only_the_public_key()
    {
        var session = _issuer.Issue(Guid.CreateVersion7(), "employee", Guid.CreateVersion7(), null);
        using var rsa = System.Security.Cryptography.RSA.Create();
        rsa.ImportFromPem(TestTokens.Instance.PublicKeyPem);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(session.AccessToken, new TokenValidationParameters
        {
            ValidIssuer = TestTokens.Issuer,
            ValidAudience = TestTokens.Audience,
            IssuerSigningKey = new RsaSecurityKey(rsa) { CryptoProviderFactory = new CryptoProviderFactory() },
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            // The token was issued at a fixed past time.
            ValidateLifetime = false,
        });

        Assert.True(result.IsValid, result.Exception?.Message);
    }

    public void Dispose() => _issuer.Dispose();
}
