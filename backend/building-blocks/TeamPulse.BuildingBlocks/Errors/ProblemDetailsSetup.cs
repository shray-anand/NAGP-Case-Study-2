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
/// trace exists. Server errors never carry internal detail.
/// </summary>
public static partial class ProblemDetailsSetup
{
    public const string UnhandledExceptionEventName = "unhandled_exception";

    internal static void AddTeamPulseProblemDetails(IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = Customize);
        services.AddExceptionHandler<UnhandledExceptionLogger>();
    }

    private static void Customize(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;
        var http = context.HttpContext;

        var status = problem.Status ??= http.Response.StatusCode;
        problem.Title ??= ReasonPhrases.GetReasonPhrase(status) is { Length: > 0 } phrase ? phrase : "Error";
        problem.Type ??= "about:blank";
        problem.Instance ??= http.Request.Path.Value;
        if (status >= StatusCodes.Status500InternalServerError)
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

    /// <summary>
    /// Logs <c>unhandled_exception</c> once, then lets the exception handler write a 500 problem
    /// response. The full exception goes to the log, never to the response.
    /// </summary>
    private sealed partial class UnhandledExceptionLogger(ILogger<UnhandledExceptionLogger> logger) : IExceptionHandler
    {
        public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            LogUnhandled(logger, exception);
            return ValueTask.FromResult(false);
        }

        [LoggerMessage(EventId = 1002, EventName = UnhandledExceptionEventName, Level = LogLevel.Error,
            Message = "Unhandled exception while processing the request")]
        private static partial void LogUnhandled(ILogger logger, Exception exception);
    }
}
