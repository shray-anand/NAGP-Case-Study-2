using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TeamPulse.BuildingBlocks.Configuration;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>
/// RS256 token validation with JwtBearer (research R3). The public key comes from configuration;
/// there is no JWKS fetch (system design D5).
/// </summary>
internal static class JwtSetup
{
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromSeconds(60);

    public static void AddTeamPulseAuthentication(IServiceCollection services)
    {
        services.AddSingleton<SigningKey>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>, SigningKey>((options, auth, key) => Configure(options, auth.Value, key));
        Policies.AddTeamPulseAuthorization(services);
    }

    private static void Configure(JwtBearerOptions options, AuthOptions auth, SigningKey key)
    {
        // Keep "sub" and "role" as they are in the token instead of mapping them to WS-* URIs.
        options.MapInboundClaims = false;
        options.IncludeErrorDetails = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = auth.Issuer,
            ValidAudience = auth.Audience,
            IssuerSigningKey = key.Get(auth.PublicKeyPem),
            // Only RS256: blocks "alg: none" and HS256 key confusion.
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ClockSkew = ClockTolerance,
            NameClaimType = TeamPulseClaims.Subject,
            RoleClaimType = TeamPulseClaims.Role,
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = RequiredClaims.OnTokenValidatedAsync,
            OnChallenge = AuthFailureLogging.OnChallengeAsync,
        };
    }

    /// <summary>Owns the RSA key for the application's lifetime.</summary>
    private sealed class SigningKey : IDisposable
    {
        private readonly Lock _lock = new();
        private RSA? _rsa;
        private RsaSecurityKey? _key;

        public RsaSecurityKey Get(string pem)
        {
            lock (_lock)
            {
                if (_key is null)
                {
                    _rsa = RSA.Create();
                    _rsa.ImportFromPem(pem);
                    _key = new RsaSecurityKey(_rsa)
                    {
                        // The default factory caches signature providers process-wide by key
                        // thumbprint. A private factory ties the cache to this key, so disposing
                        // the RSA instance can never leave a stale provider for another host.
                        CryptoProviderFactory = new CryptoProviderFactory(),
                    };
                }

                return _key;
            }
        }

        public void Dispose() => _rsa?.Dispose();
    }
}
