using TeamPulse.BuildingBlocks;
using TeamPulse.Identity.Api.Accounts;
using TeamPulse.Identity.Api.Admin;
using TeamPulse.Identity.Api.Teams;

namespace TeamPulse.Identity.Api;

/// <summary>
/// Every Identity operation, under <c>/api/identity</c> (contracts/openapi/identity.yaml). Endpoints
/// are protected by default; the anonymous ones say so explicitly. Each declares exactly the
/// response codes of its contract operation, maps the request to a use case and its result to HTTP.
/// </summary>
public static class IdentityEndpoints
{
    #region Public methods

    /// <summary>Maps the Identity API.</summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application, for chaining.</returns>
    public static WebApplication MapIdentityApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var api = app.MapTeamPulseApi();
        SignInEndpoint.Map(api);
        RegistrationEndpoint.Map(api);
        TeamListEndpoint.Map(api);
        MeEndpoint.Map(api);
        AdminEndpoints.Map(api);
        return app;
    }

    #endregion
}
