using TeamPulse.Identity.Domain.Users;
using TeamPulse.Identity.Infrastructure.Persistence;

namespace TeamPulse.Identity.Infrastructure.Queries;

/// <summary>Joins users with their home and managed teams, for the read-side queries.</summary>
public static class UserRows
{
    #region Public methods

    /// <summary>Projects <paramref name="users"/> to <see cref="UserRow"/>s.</summary>
    /// <param name="db">The context the teams are read from.</param>
    /// <param name="users">The filtered users.</param>
    /// <returns>The query, still composable: order and page it before enumerating.</returns>
    public static IQueryable<UserRow> Query(IdentityDbContext db, IQueryable<User> users)
    {
        ArgumentNullException.ThrowIfNull(db);
        return from u in users
               join team in db.Teams on u.TeamId equals team.Id
               join managed in db.Teams on u.ManagedTeamId equals (Guid?)managed.Id into managedTeams
               from m in managedTeams.DefaultIfEmpty()
               select new UserRow
               {
                   Id = u.Id,
                   Email = u.Email,
                   DisplayName = u.DisplayName,
                   Role = u.Role,
                   TeamId = team.Id,
                   TeamName = team.Name,
                   ManagedTeamId = m == null ? null : m.Id,
                   ManagedTeamName = m == null ? null : m.Name,
                   Status = u.Status,
                   CreatedAt = u.CreatedAt,
               };
    }

    #endregion
}
