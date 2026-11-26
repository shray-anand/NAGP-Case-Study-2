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
internal sealed partial class CorrelationMiddleware(RequestDelegate next, ILogger<CorrelationMiddleware> logger)
{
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

        using var scope = logger.BeginScope(new CorrelationScope(id));
        var started = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            if (!context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
            {
                LogRequest(
                    logger,
                    context.Request.Method,
                    context.Request.Path.Value ?? "/",
                    context.Response.StatusCode,
                    (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
        }
    }

    [LoggerMessage(EventId = 1, EventName = "Request", Level = LogLevel.Information,
        Message = "{method} {path} responded {status} in {durationMs} ms")]
    private static partial void LogRequest(ILogger logger, string method, string path, int status, long durationMs);

    /// <summary>The logging scope: a single <c>correlationId</c> property.</summary>
    private sealed class CorrelationScope(string id) : IReadOnlyList<KeyValuePair<string, object?>>
    {
        public int Count => 1;

        public KeyValuePair<string, object?> this[int index] =>
            index == 0 ? new(CorrelationId.LogScopeKey, id) : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            yield return this[0];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override string ToString() => $"{CorrelationId.LogScopeKey}:{id}";
    }
}
