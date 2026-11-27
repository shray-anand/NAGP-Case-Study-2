using Microsoft.EntityFrameworkCore;
using TeamPulse.Identity.Application.Accounts;
using TeamPulse.Identity.Infrastructure.Persistence;

namespace TeamPulse.Identity.Infrastructure.Queries;

/// <summary>The EF Core <see cref="IAccountQueries"/>: untracked reads joined with the teams.</summary>
public sealed class AccountQueries : IAccountQueries
{
    #region Constants and fields

    /// <summary>The request's context.</summary>
    private readonly IdentityDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="db">The request's context.</param>
    public AccountQueries(IdentityDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<Account?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await UserRows.Query(_db, _db.Users.AsNoTracking().Where(u => u.Id == id)).FirstOrDefaultAsync(cancellationToken);
        return row is null
            ? null
            : new Account(row.Id, row.Email.Value, row.DisplayName, row.Role.Value, row.Team(), row.ManagedTeam());
    }

    #endregion
}
