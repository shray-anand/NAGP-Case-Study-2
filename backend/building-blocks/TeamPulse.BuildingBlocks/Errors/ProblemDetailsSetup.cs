using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TeamPulse.BuildingBlocks.Correlation;

namespace TeamPulse.BuildingBlocks.Errors;

/// <summary>
/// RFC 9457 problem details for every error (data-model.md section 3, research R4). Each body has
/// <c>type</c>, <c>title</c>, <c>status</c> and <c>correlationId</c>, plus <c>traceId</c> when a
/// trace exists. Server errors never carry internal detail; a deliberate 503 keeps its fixed
/// "try again" detail.
/// </summary>
public static partial class ProblemDetailsSetup
{
    #region Constants and fields

    /// <summary>The event name of the one log entry written per unhandled exception.</summary>
    public const string UnhandledExceptionEventName = "unhandled_exception";

    #endregion

    #region Public methods

    /// <summary>Registers the problem details customisation and the unhandled-exception logger.</summary>
    /// <param name="services">The service collection.</param>
    internal static void AddTeamPulseProblemDetails(IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = Customize);
        services.AddExceptionHandler<UnhandledExceptionLogger>();
    }

    #endregion

    #region Private methods

    /// <summary>
    /// Fills the standard fields, strips detail from server errors, and replaces the framework's
    /// extensions with <c>correlationId</c> and a plain hex <c>traceId</c>.
    /// </summary>
    private static void Customize(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;
        var http = context.HttpContext;

        var status = problem.Status ??= http.Response.StatusCode;
        problem.Title ??= ReasonPhrases.GetReasonPhrase(status) is { Length: > 0 } phrase ? phrase : "Error";
        problem.Type ??= "about:blank";
        problem.Instance ??= http.Request.Path.Value;
        // Server errors never carry detail, except a 503 a use case returned on purpose: its detail
        // is a fixed, user-facing "try again" message (specs/003-habits-activity-logging research R10).
        if (status >= StatusCodes.Status500InternalServerError && status != StatusCodes.Status503ServiceUnavailable)
        {
            problem.Detail = null;
        }

        // The framework adds these in Development and as a W3C "traceparent"-style id; replace them.
        problem.Extensions.Remove("exception");
        problem.Extensions.Remove("traceId");

        problem.Extensions["correlationId"] = CorrelationId.FromHttpContext(http);
        var activity = http.Features.Get<IHttpActivityFeature>()?.Activity ?? Activity.Current;
        if (activity is not null && activity.TraceId != default)
        {
            problem.Extensions["traceId"] = activity.TraceId.ToHexString();
        }
    }

    #endregion

    #region Nested types

    /// <summary>
    /// Logs <c>unhandled_exception</c> once, then lets the exception handler write a 500 problem
    /// response. The full exception goes to the log, never to the response.
    /// </summary>
    /// <param name="logger">Writes the <c>unhandled_exception</c> entry.</param>
    private sealed partial class UnhandledExceptionLogger(ILogger<UnhandledExceptionLogger> logger) : IExceptionHandler
    {
        /// <summary>Logs the exception and reports it unhandled, so the default 500 response follows.</summary>
        public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            LogUnhandled(logger, exception);
            return ValueTask.FromResult(false);
        }

        /// <summary>The <c>unhandled_exception</c> entry, with the full exception.</summary>
        [LoggerMessage(EventId = 1002, EventName = UnhandledExceptionEventName, Level = LogLevel.Error,
            Message = "Unhandled exception while processing the request")]
        private static partial void LogUnhandled(ILogger logger, Exception exception);
    }

    #endregion
}
