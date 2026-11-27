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
    #region Constants and fields

    /// <summary>How far <c>exp</c> and <c>nbf</c> may be off, to absorb clock drift between hosts.</summary>
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromSeconds(60);

    #endregion

    #region Public methods

    /// <summary>
    /// Registers JwtBearer as the default scheme, configured from the validated
    /// <see cref="AuthOptions"/>, and the TeamPulse authorization policies.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddTeamPulseAuthentication(IServiceCollection services)
    {
        services.AddSingleton<SigningKey>();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>, SigningKey>((options, auth, key) => Configure(options, auth.Value, key));
        Policies.AddTeamPulseAuthorization(services);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Sets the validation rules: RS256 only, issuer, audience, lifetime and signature all checked,
    /// no error details in the challenge, and the required-claims and failure-logging events.
    /// </summary>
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

    #endregion

    #region Nested types

    /// <summary>Owns the RSA key for the application's lifetime.</summary>
    private sealed class SigningKey : IDisposable
    {
        /// <summary>Guards the one-time import of the key.</summary>
        private readonly Lock _lock = new();

        /// <summary>The imported public key, disposed with the container.</summary>
        private RSA? _rsa;

        /// <summary>The security key over <see cref="_rsa"/>, created on first use.</summary>
        private RsaSecurityKey? _key;

        /// <summary>The security key for <paramref name="pem"/>, imported on the first call only.</summary>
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

        /// <summary>Releases the RSA key.</summary>
        public void Dispose() => _rsa?.Dispose();
    }

    #endregion
}
