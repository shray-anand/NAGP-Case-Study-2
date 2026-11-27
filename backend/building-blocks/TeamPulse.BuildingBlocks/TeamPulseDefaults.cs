using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Configuration;
using TeamPulse.BuildingBlocks.Correlation;
using TeamPulse.BuildingBlocks.Errors;
using TeamPulse.BuildingBlocks.Logging;
using TeamPulse.BuildingBlocks.OpenApi;
using TeamPulse.BuildingBlocks.Telemetry;

namespace TeamPulse.BuildingBlocks;

/// <summary>
/// The single call pair every TeamPulse service uses. It gives each service:
/// - RS256 token validation with secure-by-default role policies
/// - RFC 9457 errors
/// - correlation IDs
/// - flat JSON logs with a countable auth_failed event
/// - OpenTelemetry
/// - <c>/health</c>
/// - the built-in OpenAPI document
/// A service with no public API (Notification) skips the token, policy and OpenAPI parts.
/// </summary>
public static class TeamPulseDefaults
{
    #region Public methods

    /// <summary>Registers the shared platform behaviour for <paramref name="service"/>.</summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="service">The service being built.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static WebApplicationBuilder AddTeamPulseDefaults(
        this WebApplicationBuilder builder, TeamPulseServiceDescriptor service)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(service);

        ConfigurationSetup.UseEnvironmentOnly(builder.Configuration);
        builder.Services.AddSingleton(service);

        LoggingSetup.AddTeamPulseLogging(builder, service);
        TelemetrySetup.AddTeamPulseTelemetry(builder, service);
        ProblemDetailsSetup.AddTeamPulseProblemDetails(builder.Services);
        CorrelationHandler.Register(builder.Services);
        builder.Services.AddHealthChecks();

        if (service.HasPublicApi)
        {
            ConfigurationSetup.AddAuthOptions(builder.Services);
            JwtSetup.AddTeamPulseAuthentication(builder.Services);
            OpenApiSetup.AddTeamPulseOpenApi(builder.Services, service);
        }

        return builder;
    }

    /// <summary>Adds the shared middleware and the platform endpoints.</summary>
    /// <param name="app">The application, built after <see cref="AddTeamPulseDefaults"/>.</param>
    /// <returns>The same application, for chaining.</returns>
    public static WebApplication UseTeamPulseDefaults(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var service = app.Services.GetRequiredService<TeamPulseServiceDescriptor>();

        // Order matters: correlation first, so every later log entry and error body carries the ID.
        app.UseMiddleware<CorrelationMiddleware>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRouting();
        if (service.HasPublicApi)
        {
            app.UseAuthentication();
            // After JwtBearer has validated the token, before any policy is evaluated (D19).
            app.UseMiddleware<TeamPulseAuthMiddleware>();
            app.UseAuthorization();
        }

        // MapHealthChecks rather than MapGet keeps /health out of the OpenAPI document.
        app.MapHealthChecks("/health").AllowAnonymous();
        if (service.PathPrefix is { } prefix)
        {
            OpenApiSetup.MapTeamPulseOpenApi(app, prefix);
        }

        // Anything no endpoint matches is a 404 problem. Without this anonymous catch-all, the
        // fallback authorization policy would turn an unknown path into a 401.
        app.MapFallback("{**path}", static context =>
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            })
            .AllowAnonymous()
            .ExcludeFromDescription();

        return app;
    }

    /// <summary>
    /// Runs the service until shutdown. Returns exit code 1 when the host fails to start, whether
    /// from invalid configuration (FR-021) or from any other startup failure, such as a database
    /// that never becomes reachable (specs/002-identity research R5). The host has already logged
    /// "Hosting failed to start"; configuration messages name the setting and never its value.
    /// Without this, an unhandled startup exception crashes the runtime with exit code 139.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns>The process exit code: 0 after a clean shutdown, 1 when startup failed.</returns>
    public static int RunTeamPulse(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        try
        {
            app.Run();
            return 0;
        }
#pragma warning disable CA1031 // Any startup failure must become exit code 1; it is already logged.
        catch (Exception)
#pragma warning restore CA1031
        {
            return 1;
        }
    }

    /// <summary>
    /// The route group for this service's API, under its path prefix. Endpoints mapped here require
    /// an authenticated caller unless marked <c>AllowAnonymous</c>.
    /// </summary>
    /// <param name="app">The application.</param>
    /// <returns>The route group under the service's path prefix.</returns>
    /// <exception cref="InvalidOperationException">The service has no public API prefix.</exception>
    public static RouteGroupBuilder MapTeamPulseApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var service = app.Services.GetRequiredService<TeamPulseServiceDescriptor>();
        var prefix = service.PathPrefix
            ?? throw new InvalidOperationException($"The {service.Name} service has no public API prefix.");
        return app.MapGroup(prefix);
    }

    #endregion
}
