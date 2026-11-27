using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Logging;

/// <summary>
/// JSON logs on stdout (research R2). The level comes from <c>Logging__LogLevel__Default</c>.
/// </summary>
internal static class LoggingSetup
{
    #region Public methods

    /// <summary>
    /// Replaces the default providers with the console and <see cref="TeamPulseJsonFormatter"/>, and
    /// silences framework categories that would log the query string or duplicate our own entries.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="service">The service whose name every entry carries.</param>
    public static void AddTeamPulseLogging(WebApplicationBuilder builder, TeamPulseServiceDescriptor service)
    {
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.FormatterName = TeamPulseJsonFormatter.FormatterName);
        builder.Logging.AddConsoleFormatter<TeamPulseJsonFormatter, TeamPulseJsonFormatterOptions>(options =>
        {
            options.Service = service.Name;
            options.IncludeScopes = true;
            options.UseUtcTimestamp = true;
        });

        // Framework request logs include the query string, which is never logged (data-model.md
        // section 4). CorrelationMiddleware writes one request line per request instead.
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
        // ProblemDetailsSetup logs unhandled exceptions once, as unhandled_exception.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", LogLevel.None);
        // Services are stateless (bearer tokens, no cookies), so the data-protection key ring is
        // never used and its "keys are not persisted" warning doesn't apply.
        builder.Logging.AddFilter("Microsoft.AspNetCore.DataProtection", LogLevel.Error);
    }

    #endregion
}
