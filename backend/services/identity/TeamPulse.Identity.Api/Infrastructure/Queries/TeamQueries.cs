using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Teams;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Domain.Users;
using TeamPulse.Identity.Infrastructure.Persistence;

namespace TeamPulse.Identity.Infrastructure.Queries;

/// <summary>The EF Core <see cref="ITeamQueries"/>.</summary>
public sealed class TeamQueries : ITeamQueries
{
    #region Constants and fields

    /// <summary>The request's context.</summary>
    private readonly IdentityDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="db">The request's context.</param>
    public TeamQueries(IdentityDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<PagedResponse<TeamRef>> ListAsync(PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var total = await _db.Teams.CountAsync(cancellationToken);
        var items = await Ordered(page)
            .Select(t => new TeamRef(t.Id, t.Name))
            .ToListAsync(cancellationToken);
        return new PagedResponse<TeamRef>(items, page.Page, page.Size, total);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<AdminTeam>> ListWithMemberCountsAsync(PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var total = await _db.Teams.CountAsync(cancellationToken);
        var items = await Ordered(page)
            .Select(t => new AdminTeam(
                t.Id,
                t.Name,
                _db.Users.Count(u => u.TeamId == t.Id && u.Status == AccountStatus.Active),
                t.CreatedAt))
            .ToListAsync(cancellationToken);
        return new PagedResponse<AdminTeam>(items, page.Page, page.Size, total);
    }

    #endregion

    #region Private methods

    /// <summary>One page of teams, ordered by the byte order of the normalised name, then ID.</summary>
    private IQueryable<Team> Ordered(PageRequest page) => _db.Teams.AsNoTracking()
        .OrderBy(t => EF.Functions.Collate(t.NormalizedName, "C"))
        .ThenBy(t => t.Id)
        .Skip(page.Skip)
        .Take(page.Size);

    #endregion
}
