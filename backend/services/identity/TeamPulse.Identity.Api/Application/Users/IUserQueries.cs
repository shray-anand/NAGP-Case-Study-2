using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Application.Common;

namespace TeamPulse.Identity.Application.Users;

/// <summary>Read-side queries for the administrator's user views.</summary>
public interface IUserQueries
{
    #region Public methods

    /// <summary>Users matching <paramref name="filter"/>, ordered by display name, then ID.</summary>
    /// <param name="filter">The filters.</param>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The page of users.</returns>
    Task<PagedResponse<AdminUser>> ListAsync(UserFilter filter, PageRequest page, CancellationToken cancellationToken);

    /// <summary>One user, from the current stored state.</summary>
    /// <param name="id">The account ID.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The user, or null.</returns>
    Task<AdminUser?> FindAsync(Guid id, CancellationToken cancellationToken);

    #endregion
}
