using System.Collections;
using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Correlation;

/// <summary>
/// Assigns the request's correlation ID (research R5): opens a logging scope with
/// <c>correlationId</c>, tags the trace span, sets exactly one response header, and logs one
/// <c>request</c> line per request with the path but never the query string.
/// </summary>
internal sealed partial class CorrelationMiddleware
{
    #region Constants and fields

    /// <summary>The rest of the pipeline.</summary>
    private readonly RequestDelegate _next;

    /// <summary>Writes the scope and the <c>request</c> line.</summary>
    private readonly ILogger<CorrelationMiddleware> _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the middleware.</summary>
    /// <param name="next">The rest of the pipeline.</param>
    /// <param name="logger">Writes the scope and the <c>request</c> line.</param>
    public CorrelationMiddleware(RequestDelegate next, ILogger<CorrelationMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Keeps a single valid inbound ID or creates one, then runs the rest of the pipeline in its log
    /// scope. Health checks are not logged, so probes don't flood the request log.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the rest of the pipeline has.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        var inbound = context.Request.Headers[CorrelationId.HeaderName];
        var id = inbound.Count == 1 && CorrelationId.IsValid(inbound[0]) ? inbound[0]! : CorrelationId.NewId();

        CorrelationId.Assign(context, id);
        (context.Features.Get<IHttpActivityFeature>()?.Activity ?? Activity.Current)?.SetTag(CorrelationId.ActivityTagName, id);
        context.Response.OnStarting(
            static state =>
            {
                var (ctx, correlationId) = ((HttpContext, string))state;
                ctx.Response.Headers[CorrelationId.HeaderName] = correlationId;
                return Task.CompletedTask;
            },
            (context, id));

        using var scope = _logger.BeginScope(new CorrelationScope(id));
        var started = Stopwatch.GetTimestamp();
        try
        {
            await _next(context);
        }
        finally
        {
            if (!context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
            {
                LogRequest(
                    _logger,
                    context.Request.Method,
                    context.Request.Path.Value ?? "/",
                    context.Response.StatusCode,
                    (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
        }
    }

    #endregion

    #region Private methods

    /// <summary>The one <c>request</c> line per request: method, path, status and duration.</summary>
    [LoggerMessage(EventId = 1, EventName = "Request", Level = LogLevel.Information,
        Message = "{method} {path} responded {status} in {durationMs} ms")]
    private static partial void LogRequest(ILogger logger, string method, string path, int status, long durationMs);

    #endregion

    #region Nested types

    /// <summary>The logging scope: a single <c>correlationId</c> property.</summary>
    /// <param name="id">The request's correlation ID.</param>
    private sealed class CorrelationScope(string id) : IReadOnlyList<KeyValuePair<string, object?>>
    {
        /// <summary>The scope always holds exactly one property.</summary>
        public int Count => 1;

        /// <summary>The <c>correlationId</c> property at index 0.</summary>
        public KeyValuePair<string, object?> this[int index] =>
            index == 0 ? new(CorrelationId.LogScopeKey, id) : throw new ArgumentOutOfRangeException(nameof(index));

        /// <summary>Yields the single property.</summary>
        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            yield return this[0];
        }

        /// <summary>The non-generic form, for providers that enumerate scopes untyped.</summary>
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>The scope as text, for providers that print scopes rather than read their properties.</summary>
        public override string ToString() => $"{CorrelationId.LogScopeKey}:{id}";
    }

    #endregion
}
