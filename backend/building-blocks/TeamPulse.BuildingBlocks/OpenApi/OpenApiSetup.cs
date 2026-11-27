using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace TeamPulse.BuildingBlocks.OpenApi;

/// <summary>
/// The built-in OpenAPI document, served anonymously at <c>&lt;prefix&gt;/openapi/v1.json</c>
/// with the <c>bearerAuth</c> scheme of <c>contracts/openapi/*.yaml</c> (research R6).
/// </summary>
internal static class OpenApiSetup
{
    #region Constants and fields

    /// <summary>The one document each service publishes.</summary>
    public const string DocumentName = "v1";

    /// <summary>The security scheme name, matching the hand-written contracts.</summary>
    public const string SecuritySchemeName = "bearerAuth";

    #endregion

    #region Public methods

    /// <summary>
    /// Registers the document with the service's title, a document-wide bearer requirement, and no
    /// requirement on anonymous operations.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="service">The service the document describes.</param>
    public static void AddTeamPulseOpenApi(IServiceCollection services, TeamPulseServiceDescriptor service) =>
        services.AddOpenApi(DocumentName, options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = $"TeamPulse {service.Name} API";
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[SecuritySchemeName] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "RS256 access token issued by the Identity service.",
                };
                document.Security =
                [
                    new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(SecuritySchemeName, document)] = [] },
                ];
                return Task.CompletedTask;
            });

            // Anonymous operations override the document-level bearer requirement with an empty
            // list, as the contracts declare them (specs/002-identity research R9).
            options.AddOperationTransformer((operation, context, _) =>
            {
                if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
                {
                    operation.Security = [];
                }

                return Task.CompletedTask;
            });
        });

    /// <summary>Serves the document anonymously under the service's gateway prefix.</summary>
    /// <param name="app">The application.</param>
    /// <param name="prefix">The service's route prefix, such as <c>/api/identity</c>.</param>
    public static void MapTeamPulseOpenApi(WebApplication app, string prefix) =>
        app.MapOpenApi($"{prefix}/openapi/{{documentName}}.json").AllowAnonymous();

    #endregion
}
