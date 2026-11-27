using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>
/// Logs exactly one <c>auth_failed</c> per rejected request, in <c>OnChallenge</c> (research R3),
/// so missing tokens are counted too. The token itself is never logged. Identity's sign-in writes
/// the same event through <see cref="Write"/>, so the alarm's one metric filter counts both.
/// </summary>
public static partial class AuthFailureLogging
{
    #region Constants and fields

    /// <summary>The log category of every <c>auth_failed</c> entry.</summary>
    public const string Category = "TeamPulse.Authentication";

    /// <summary>The event ID shared by both forms of the <c>auth_failed</c> entry.</summary>
    private const int EventId = 1001;

    #endregion

    #region Public methods

    /// <summary>
    /// Writes one <c>auth_failed</c> entry with <paramref name="reason"/>. <paramref name="attemptKey"/>
    /// (sign-in only) is an opaque hash prefix that links repeated attempts; the entry has no
    /// <c>attemptKey</c> property when it is null.
    /// </summary>
    /// <param name="logger">The logger to write with.</param>
    /// <param name="reason">One of the <see cref="AuthFailureReasons"/> values.</param>
    /// <param name="attemptKey">The opaque attempt key, or null outside sign-in.</param>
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

    /// <summary>The JwtBearer <c>OnChallenge</c> handler: classifies the failure and logs it.</summary>
    /// <param name="context">The challenge of the rejected request.</param>
    /// <returns>A completed task.</returns>
    internal static Task OnChallengeAsync(JwtBearerChallengeContext context)
    {
        var reason = AuthFailureReasons.Classify(context.Request.Headers.Authorization, context.AuthenticateFailure);
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(Category);
        LogAuthFailed(logger, reason);
        return Task.CompletedTask;
    }

    #endregion

    #region Private methods

    /// <summary>The <c>auth_failed</c> entry without an attempt key.</summary>
    [LoggerMessage(EventId = EventId, EventName = AuthFailureReasons.EventName, Level = LogLevel.Warning,
        Message = "Request authentication failed: {reason}")]
    private static partial void LogAuthFailed(ILogger logger, string reason);

    #endregion

    #region Nested types

    /// <summary>
    /// The same event with the attempt key. A separate class, because one class can't declare two
    /// logging methods with the same event ID.
    /// </summary>
    private static partial class SignIn
    {
        /// <summary>The <c>auth_failed</c> entry with the sign-in attempt key.</summary>
        [LoggerMessage(EventId = EventId, EventName = AuthFailureReasons.EventName, Level = LogLevel.Warning,
            Message = "Request authentication failed: {reason}, attempt {attemptKey}")]
        public static partial void LogAuthFailed(ILogger logger, string reason, string attemptKey);
    }

    #endregion
}
