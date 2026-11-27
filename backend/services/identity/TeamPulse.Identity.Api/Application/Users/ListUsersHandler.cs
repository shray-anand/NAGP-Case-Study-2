using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Validation;

namespace TeamPulse.Identity.Application.Users;

/// <summary>Users for administrators, filtered by team, role and status (US4, FR-019).</summary>
public sealed class ListUsersHandler
{
    #region Constants and fields

    /// <summary>Reads the users.</summary>
    private readonly IUserQueries _users;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="users">Reads the users.</param>
    public ListUsersHandler(IUserQueries users)
    {
        _users = users;
    }

    #endregion

    #region Public methods

    /// <summary>Lists one page of users.</summary>
    /// <param name="teamId">The raw <c>teamId</c> filter.</param>
    /// <param name="role">The raw <c>role</c> filter.</param>
    /// <param name="status">The raw <c>status</c> filter.</param>
    /// <param name="page">The raw <c>page</c>.</param>
    /// <param name="pageSize">The raw <c>pageSize</c>.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page, or field errors.</returns>
    public async Task<Result<PagedResponse<AdminUser>>> HandleAsync(
        string? teamId, string? role, string? status, string? page, string? pageSize, CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var filter = new UserFilter(
            FieldRules.TeamIdFilter(teamId, errors),
            FieldRules.RoleFilter(role, errors),
            FieldRules.StatusFilter(status, errors));
        var request = FieldRules.Paging(page, pageSize, errors);
        if (errors.HasErrors)
        {
            return Failure.Validation(errors);
        }

        return await _users.ListAsync(filter, request, cancellationToken);
    }

    #endregion
}
