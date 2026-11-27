using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>The <c>reason</c> values of the <c>auth_failed</c> event (data-model.md section 1).</summary>
public static class AuthFailureReasons
{
    public const string EventName = "auth_failed";

    public const string MissingToken = "missing_token";
    public const string Malformed = "malformed";
    public const string InvalidAlgorithm = "invalid_algorithm";
    public const string InvalidSignature = "invalid_signature";
    public const string InvalidIssuer = "invalid_issuer";
    public const string InvalidAudience = "invalid_audience";
    public const string Expired = "expired";
    public const string NotYetValid = "not_yet_valid";
    public const string MissingClaim = "missing_claim";

    /// <summary>
    /// Sign-in: an unknown email address, a wrong password or a deactivated account. The entry
    /// never says which (specs/002-identity data-model.md section 6).
    /// </summary>
    public const string InvalidCredentials = "invalid_credentials";

    /// <summary>Sign-in refused because the email and client address pair is locked.</summary>
    public const string Throttled = "throttled";

    private const string RequiredAlgorithm = SecurityAlgorithms.RsaSha256;

    /// <summary>
    /// Maps a rejected request to exactly one reason. The token header is read first: JwtBearer
    /// reports <c>none</c> and HS256 as signature or key failures, but they are algorithm failures.
    /// </summary>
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

    // Reads "alg" from the JOSE header without trusting anything else in the token.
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
}

/// <summary>
/// Logs exactly one <c>auth_failed</c> per rejected request, in <c>OnChallenge</c> (research R3),
/// so missing tokens are counted too. The token itself is never logged. Identity's sign-in writes
/// the same event through <see cref="Write"/>, so the alarm's one metric filter counts both.
/// </summary>
public static partial class AuthFailureLogging
{
    public const string Category = "TeamPulse.Authentication";

    private const int EventId = 1001;

    /// <summary>
    /// Writes one <c>auth_failed</c> entry with <paramref name="reason"/>. <paramref name="attemptKey"/>
    /// (sign-in only) is an opaque hash prefix that links repeated attempts; the entry has no
    /// <c>attemptKey</c> property when it is null.
    /// </summary>
    public static void Write(ILogger logger, string reason, string? attemptKey = null)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentException.ThrowIfNullOrEmpty(reason);
        if (attemptKey is null)
        {
            LogAuthFailed(logger, reason);
        }
        else
        {
            SignIn.LogAuthFailed(logger, reason, attemptKey);
        }
    }

    internal static Task OnChallengeAsync(JwtBearerChallengeContext context)
    {
        var reason = AuthFailureReasons.Classify(context.Request.Headers.Authorization, context.AuthenticateFailure);
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(Category);
        LogAuthFailed(logger, reason);
        return Task.CompletedTask;
    }

    [LoggerMessage(EventId = EventId, EventName = AuthFailureReasons.EventName, Level = LogLevel.Warning,
        Message = "Request authentication failed: {reason}")]
    private static partial void LogAuthFailed(ILogger logger, string reason);

    // The same event with the attempt key. A separate class, because one class can't declare two
    // logging methods with the same event ID.
    private static partial class SignIn
    {
        [LoggerMessage(EventId = EventId, EventName = AuthFailureReasons.EventName, Level = LogLevel.Warning,
            Message = "Request authentication failed: {reason}, attempt {attemptKey}")]
        public static partial void LogAuthFailed(ILogger logger, string reason, string attemptKey);
    }
}
