using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Authentication;

/// <summary>
/// Resolves the caller once per request (system design D19). It runs after JwtBearer, which has
/// already checked the signature, lifetime and required claims, and before authorization. For an
/// authenticated request it:
/// - stores the <see cref="CallerContext"/> as an <see cref="ICallerFeature"/>, which endpoint
///   parameters and <see cref="CallerContextExtensions.GetCaller"/> read;
/// - adds <c>callerId</c>, <c>callerRole</c> and <c>callerTeamId</c> to every log entry written
///   while the request runs (opaque IDs and a role only, never a token or an email address);
/// - tags the request's trace span with the same values.
/// Anonymous requests pass through unchanged.
/// </summary>
public sealed class TeamPulseAuthMiddleware
{
    #region Constants and fields

    /// <summary>The log field with the caller's user ID.</summary>
    public const string CallerIdKey = "callerId";

    /// <summary>The log field with the caller's role.</summary>
    public const string CallerRoleKey = "callerRole";

    /// <summary>The log field with the caller's team ID.</summary>
    public const string CallerTeamIdKey = "callerTeamId";

    /// <summary>The trace tag with the caller's user ID (OpenTelemetry <c>enduser.id</c>).</summary>
    public const string UserIdTag = "enduser.id";

    /// <summary>The trace tag with the caller's role (OpenTelemetry <c>enduser.role</c>).</summary>
    public const string RoleTag = "enduser.role";

    /// <summary>The rest of the pipeline.</summary>
    private readonly RequestDelegate _next;

    #endregion

    #region Constructors

    /// <summary>Creates the middleware.</summary>
    /// <param name="next">The rest of the pipeline.</param>
    public TeamPulseAuthMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    #endregion

    #region Public methods

    /// <summary>Resolves the caller, if any, and runs the rest of the pipeline in its log scope.</summary>
    /// <param name="context">The request.</param>
    /// <param name="logger">Any logger: scopes are shared by every logger of the factory.</param>
    /// <returns>A task that completes when the rest of the pipeline has.</returns>
    public async Task InvokeAsync(HttpContext context, ILogger<TeamPulseAuthMiddleware> logger)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(logger);
        if (context.User.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        var caller = CallerContext.FromPrincipal(context.User);
        context.Features.Set<ICallerFeature>(new CallerFeature(caller));
        Activity.Current?.SetTag(UserIdTag, caller.UserId).SetTag(RoleTag, caller.Role);

        using (logger.BeginScope(LogScope(caller)))
        {
            await _next(context);
        }
    }

    #endregion

    #region Private methods

    /// <summary>The caller's fields as a structured log scope.</summary>
    private static KeyValuePair<string, object?>[] LogScope(CallerContext caller) =>
    [
        new(CallerIdKey, caller.UserId),
        new(CallerRoleKey, caller.Role),
        new(CallerTeamIdKey, caller.TeamId),
    ];

    #endregion

    #region Nested types

    /// <summary>The feature instance stored on the request.</summary>
    /// <param name="Caller">The validated caller.</param>
    private sealed record CallerFeature(CallerContext Caller) : ICallerFeature;

    #endregion
}
