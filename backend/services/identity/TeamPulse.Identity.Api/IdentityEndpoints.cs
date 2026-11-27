using TeamPulse.BuildingBlocks;
using TeamPulse.Identity.Accounts;
using TeamPulse.Identity.Admin;
using TeamPulse.Identity.Teams;

namespace TeamPulse.Identity;

/// <summary>
/// Every Identity operation, under <c>/api/identity</c> (contracts/openapi/identity.yaml). Endpoints
/// are protected by default; the anonymous ones say so explicitly. Each declares exactly the
/// response codes of its contract operation.
/// </summary>
public static class IdentityEndpoints
{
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
}
