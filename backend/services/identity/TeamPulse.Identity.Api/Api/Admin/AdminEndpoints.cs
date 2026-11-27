using TeamPulse.BuildingBlocks.Authentication;

namespace TeamPulse.Identity.Api.Admin;

/// <summary>
/// The <c>/api/identity/admin</c> route group (research R9). Every operation that returns someone
/// else's account or changes anything beyond the caller's own session lives here, behind the
/// <c>admin</c> policy, so employees and managers get 403 before any lookup (US5-2).
/// </summary>
public static class AdminEndpoints
{
    #region Public methods

    /// <summary>Maps the group and its operations.</summary>
    /// <param name="api">The Identity route group.</param>
    public static void Map(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        var admin = api.MapGroup("/admin")
            .RequireAuthorization(Policies.Admin)
            .WithTags("Administration")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        TeamAdminEndpoints.Map(admin);
        UserAdminEndpoints.Map(admin);
    }

    #endregion
}
