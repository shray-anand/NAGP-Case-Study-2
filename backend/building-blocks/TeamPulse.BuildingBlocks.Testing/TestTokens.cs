using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TeamPulse.BuildingBlocks.Authentication;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// Builds access tokens for tests (data-model.md section 1 <c>AccessTokenClaims</c>), signed with
/// an RSA 2048 key pair generated once per test run. Tokens are assembled by hand so each defect
/// is exactly the one intended.
/// </summary>
public sealed class TestTokens : IDisposable
{
    public const string Issuer = "teampulse-identity";
    public const string Audience = "teampulse-api";

    private readonly RSA _key = RSA.Create(2048);
    private readonly Lock _signLock = new();

    /// <summary>The key pair shared by every test in the run.</summary>
    public static TestTokens Instance { get; } = new();

    private TestTokens()
    {
        PublicKeyPem = _key.ExportSubjectPublicKeyInfoPem();
        PrivateKeyPem = _key.ExportPkcs8PrivateKeyPem();
    }

    /// <summary>The public key, as the services receive it in <c>Auth__PublicKeyPem</c>.</summary>
    public string PublicKeyPem { get; }

    /// <summary>
    /// The private key (PKCS#8 PEM), as Identity receives it in <c>Auth__PrivateKeyPem</c>. Only
    /// <see cref="IdentitySettings"/> carries it.
    /// </summary>
    public string PrivateKeyPem { get; }

    /// <summary>The Auth settings a service needs to validate these tokens.</summary>
    public IReadOnlyDictionary<string, string?> AuthSettings => new Dictionary<string, string?>
    {
        ["Auth:Issuer"] = Issuer,
        ["Auth:Audience"] = Audience,
        ["Auth:PublicKeyPem"] = PublicKeyPem,
    };

    /// <summary>
    /// The Auth settings Identity needs to issue tokens: <see cref="AuthSettings"/> plus the
    /// private key. Tokens Identity issues validate on any host that has only
    /// <see cref="AuthSettings"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string?> IdentitySettings => new Dictionary<string, string?>(AuthSettings)
    {
        ["Auth:PrivateKeyPem"] = PrivateKeyPem,
    };

    /// <summary>A valid RS256 token for <paramref name="role"/>, optionally edited.</summary>
    public string Create(
        string role = Roles.Employee,
        Action<Dictionary<string, object>>? editClaims = null,
        string algorithm = "RS256")
    {
        var now = DateTimeOffset.UtcNow;
        var claims = new Dictionary<string, object>
        {
            ["sub"] = "user-123",
            ["role"] = role,
            ["team_id"] = "team-1",
            ["iss"] = Issuer,
            ["aud"] = Audience,
            ["iat"] = now.AddMinutes(-1).ToUnixTimeSeconds(),
            ["nbf"] = now.AddMinutes(-1).ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(10).ToUnixTimeSeconds(),
        };
        if (role == Roles.Manager)
        {
            claims["managed_team_id"] = "team-1";
        }

        editClaims?.Invoke(claims);
        return Sign(algorithm, claims);
    }

    /// <summary>
    /// Each token defect with the <c>auth_failed</c> reason it must produce
    /// (data-model.md section 1 rejection reasons). Tokens are built when the test runs, so the
    /// time-based defects keep their margins.
    /// </summary>
    public static TheoryData<string, string> Defects => new()
    {
        { "garbage", AuthFailureReasons.Malformed },
        { "expired_90s_ago", AuthFailureReasons.Expired },
        { "not_before_in_120s", AuthFailureReasons.NotYetValid },
        { "wrong_issuer", AuthFailureReasons.InvalidIssuer },
        { "wrong_audience", AuthFailureReasons.InvalidAudience },
        { "tampered_signature", AuthFailureReasons.InvalidSignature },
        { "alg_none", AuthFailureReasons.InvalidAlgorithm },
        { "hs256_with_public_key", AuthFailureReasons.InvalidAlgorithm },
        { "rs512", AuthFailureReasons.InvalidAlgorithm },
        { "missing_sub", AuthFailureReasons.MissingClaim },
        { "missing_role", AuthFailureReasons.MissingClaim },
        { "unknown_role", AuthFailureReasons.MissingClaim },
        { "missing_team_id", AuthFailureReasons.MissingClaim },
        { "manager_without_managed_team_id", AuthFailureReasons.MissingClaim },
    };

    /// <summary>Builds the token for a defect named in <see cref="Defects"/>.</summary>
    public string CreateDefect(string defect)
    {
        var now = DateTimeOffset.UtcNow;
        return defect switch
        {
            "garbage" => "this-is-not-a-jwt",
            "expired_90s_ago" => Create(editClaims: c =>
            {
                c["iat"] = now.AddMinutes(-10).ToUnixTimeSeconds();
                c["nbf"] = now.AddMinutes(-10).ToUnixTimeSeconds();
                c["exp"] = now.AddSeconds(-90).ToUnixTimeSeconds();
            }),
            "not_before_in_120s" => Create(editClaims: c => c["nbf"] = now.AddSeconds(120).ToUnixTimeSeconds()),
            "wrong_issuer" => Create(editClaims: c => c["iss"] = "someone-else"),
            "wrong_audience" => Create(editClaims: c => c["aud"] = "another-api"),
            "tampered_signature" => Tamper(Create()),
            "alg_none" => Create(algorithm: "none"),
            "hs256_with_public_key" => Create(algorithm: "HS256"),
            "rs512" => Create(algorithm: "RS512"),
            "missing_sub" => Create(editClaims: c => c.Remove("sub")),
            "missing_role" => Create(editClaims: c => c.Remove("role")),
            "unknown_role" => Create(role: "superuser"),
            "missing_team_id" => Create(editClaims: c => c.Remove("team_id")),
            "manager_without_managed_team_id" => Create(Roles.Manager, c => c.Remove("managed_team_id")),
            _ => throw new ArgumentOutOfRangeException(nameof(defect), defect, "Unknown token defect."),
        };
    }

    /// <summary>A token that expired 30 seconds ago: inside the 60 s tolerance, so accepted.</summary>
    public string CreateExpiredWithinTolerance()
    {
        var now = DateTimeOffset.UtcNow;
        return Create(editClaims: c =>
        {
            c["iat"] = now.AddMinutes(-10).ToUnixTimeSeconds();
            c["nbf"] = now.AddMinutes(-10).ToUnixTimeSeconds();
            c["exp"] = now.AddSeconds(-30).ToUnixTimeSeconds();
        });
    }

    public void Dispose() => _key.Dispose();

    private string Sign(string algorithm, Dictionary<string, object> claims)
    {
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string>
        {
            ["alg"] = algorithm,
            ["typ"] = "JWT",
        }));
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(claims));
        var signingInput = Encoding.ASCII.GetBytes($"{header}.{payload}");

        // Tests run in parallel and an RSA instance isn't guaranteed to be thread-safe.
        byte[] SignRsa(HashAlgorithmName hash)
        {
            lock (_signLock)
            {
                return _key.SignData(signingInput, hash, RSASignaturePadding.Pkcs1);
            }
        }

        var signature = algorithm switch
        {
            "RS256" => SignRsa(HashAlgorithmName.SHA256),
            "RS512" => SignRsa(HashAlgorithmName.SHA512),
            // Key confusion: HMAC keyed with the public key that every service holds.
            "HS256" => HMACSHA256.HashData(Encoding.UTF8.GetBytes(PublicKeyPem), signingInput),
            "none" => [],
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "Unsupported algorithm."),
        };

        return $"{header}.{payload}.{Base64Url(signature)}";
    }

    // Flips the first signature character. The last character can't be used: it may only carry
    // padding bits, which would leave the signature bytes unchanged.
    private static string Tamper(string token)
    {
        var signatureStart = token.LastIndexOf('.') + 1;
        var chars = token.ToCharArray();
        chars[signatureStart] = chars[signatureStart] == 'A' ? 'B' : 'A';
        return new string(chars);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
