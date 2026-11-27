using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Users;
using TeamPulse.Identity.Infrastructure.Persistence;

namespace TeamPulse.Identity.Infrastructure.Queries;

/// <summary>The EF Core <see cref="IUserQueries"/>.</summary>
public sealed class UserQueries : IUserQueries
{
    #region Constants and fields

    /// <summary>The request's context.</summary>
    private readonly IdentityDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="db">The request's context.</param>
    public UserQueries(IdentityDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<PagedResponse<AdminUser>> ListAsync(UserFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var users = _db.Users.AsNoTracking();
        if (filter.TeamId is { } teamId)
        {
            users = users.Where(u => u.TeamId == teamId);
        }

        if (filter.Role is { } role)
        {
            users = users.Where(u => u.Role == role);
        }

        if (filter.Status is { } status)
        {
            users = users.Where(u => u.Status == status);
        }

        var total = await users.CountAsync(cancellationToken);
        var rows = await UserRows.Query(_db, users)
            .OrderBy(r => r.DisplayName)
            .ThenBy(r => r.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(cancellationToken);
        return new PagedResponse<AdminUser>(rows.Select(ToAdminUser).ToList(), page.Page, page.Size, total);
    }

    /// <inheritdoc />
    public async Task<AdminUser?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await UserRows.Query(_db, _db.Users.AsNoTracking().Where(u => u.Id == id)).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ToAdminUser(row);
    }

    #endregion

    #region Private methods

    /// <summary>Maps a row to the contract shape.</summary>
    private static AdminUser ToAdminUser(UserRow row) => new(
        row.Id,
        row.Email.Value,
        row.DisplayName,
        row.Role.Value,
        row.Team(),
        row.ManagedTeam(),
        row.Status.Value,
        row.CreatedAt);

    #endregion
}
