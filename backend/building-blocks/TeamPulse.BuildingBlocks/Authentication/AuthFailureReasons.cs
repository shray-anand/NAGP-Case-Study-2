using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>The <c>reason</c> values of the <c>auth_failed</c> event (data-model.md section 1).</summary>
public static class AuthFailureReasons
{
    #region Constants and fields

    /// <summary>The event name the auth-failure alarm's metric filter matches on.</summary>
    public const string EventName = "auth_failed";

    /// <summary>The request had no bearer token at all.</summary>
    public const string MissingToken = "missing_token";

    /// <summary>The token couldn't be parsed, or failed for a reason no other value covers.</summary>
    public const string Malformed = "malformed";

    /// <summary>The token wasn't signed with RS256, which includes <c>none</c> and HS256.</summary>
    public const string InvalidAlgorithm = "invalid_algorithm";

    /// <summary>The signature doesn't match the configured public key.</summary>
    public const string InvalidSignature = "invalid_signature";

    /// <summary>The token was issued by someone other than the configured issuer.</summary>
    public const string InvalidIssuer = "invalid_issuer";

    /// <summary>The token was issued for another audience.</summary>
    public const string InvalidAudience = "invalid_audience";

    /// <summary>The token's <c>exp</c> has passed, beyond the clock tolerance.</summary>
    public const string Expired = "expired";

    /// <summary>The token's <c>nbf</c> is still in the future, beyond the clock tolerance.</summary>
    public const string NotYetValid = "not_yet_valid";

    /// <summary>A signed, current token lacks a claim every token must carry.</summary>
    public const string MissingClaim = "missing_claim";

    /// <summary>
    /// Sign-in: an unknown email address, a wrong password or a deactivated account. The entry
    /// never says which (specs/002-identity data-model.md section 6).
    /// </summary>
    public const string InvalidCredentials = "invalid_credentials";

    /// <summary>Sign-in refused because the email and client address pair is locked.</summary>
    public const string Throttled = "throttled";

    /// <summary>The only algorithm a TeamPulse token may use (system design D5).</summary>
    private const string RequiredAlgorithm = SecurityAlgorithms.RsaSha256;

    #endregion

    #region Public methods

    /// <summary>
    /// Maps a rejected request to exactly one reason. The token header is read first: JwtBearer
    /// reports <c>none</c> and HS256 as signature or key failures, but they are algorithm failures.
    /// </summary>
    /// <param name="authorizationHeader">The raw <c>Authorization</c> header, if any.</param>
    /// <param name="failure">The exception JwtBearer reported, if any.</param>
    /// <returns>One of the reason constants of this class.</returns>
    public static string Classify(string? authorizationHeader, Exception? failure)
    {
        if (!TryGetBearerToken(authorizationHeader, out var token))
        {
            return MissingToken;
        }

        if (!TryReadAlgorithm(token, out var algorithm))
        {
            return Malformed;
        }

        if (!string.Equals(algorithm, RequiredAlgorithm, StringComparison.Ordinal))
        {
            return InvalidAlgorithm;
        }

        if (failure is AggregateException { InnerExceptions.Count: > 0 } aggregate)
        {
            failure = aggregate.InnerExceptions[0];
        }

        return failure switch
        {
            MissingClaimException or SecurityTokenNoExpirationException => MissingClaim,
            SecurityTokenExpiredException => Expired,
            SecurityTokenNotYetValidException => NotYetValid,
            SecurityTokenInvalidIssuerException => InvalidIssuer,
            SecurityTokenInvalidAudienceException => InvalidAudience,
            SecurityTokenInvalidAlgorithmException => InvalidAlgorithm,
            SecurityTokenSignatureKeyNotFoundException or SecurityTokenInvalidSignatureException => InvalidSignature,
            _ => Malformed,
        };
    }

    #endregion

    #region Private methods

    /// <summary>Extracts a non-empty token from a <c>Bearer</c> header; false when there is none.</summary>
    private static bool TryGetBearerToken(string? header, out string token)
    {
        token = string.Empty;
        const string Scheme = "Bearer ";
        if (header is null || !header.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        token = header[Scheme.Length..].Trim();
        return token.Length > 0;
    }

    /// <summary>Reads <c>alg</c> from the JOSE header without trusting anything else in the token.</summary>
    private static bool TryReadAlgorithm(string token, out string? algorithm)
    {
        algorithm = null;
        var dot = token.IndexOf('.', StringComparison.Ordinal);
        if (dot <= 0)
        {
            return false;
        }

        try
        {
            var json = Base64UrlEncoder.DecodeBytes(token[..dot]);
            using var header = JsonDocument.Parse(json);
            if (header.RootElement.ValueKind != JsonValueKind.Object
                || !header.RootElement.TryGetProperty("alg", out var alg)
                || alg.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            algorithm = alg.GetString();
            return true;
        }
        catch (Exception e) when (e is FormatException or JsonException or ArgumentException or DecoderFallbackException)
        {
            return false;
        }
    }

    #endregion
}
