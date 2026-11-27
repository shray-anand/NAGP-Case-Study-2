using Microsoft.EntityFrameworkCore;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Infrastructure.Persistence;

namespace TeamPulse.Identity.Infrastructure.Repositories;

/// <summary>The EF Core <see cref="ITeamRepository"/>.</summary>
public sealed class TeamRepository : ITeamRepository
{
    #region Constants and fields

    /// <summary>The request's context, shared with the unit of work.</summary>
    private readonly IdentityDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the repository.</summary>
    /// <param name="db">The request's context, shared with the unit of work.</param>
    public TeamRepository(IdentityDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Teams.AnyAsync(t => t.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<Team?> FindByNameAsync(string name, CancellationToken cancellationToken)
    {
        var normalized = Team.Normalize(name);
        return _db.Teams.FirstOrDefaultAsync(t => t.NormalizedName == normalized, cancellationToken);
    }

    /// <inheritdoc />
    public void Add(Team team) => _db.Teams.Add(team);

    #endregion
}
