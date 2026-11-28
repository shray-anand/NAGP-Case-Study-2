using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Habits.Application;
using TeamPulse.Habits.Domain.Habits;
using TeamPulse.Habits.Infrastructure.Persistence;

namespace TeamPulse.Habits.Infrastructure.Queries;

/// <summary>
/// The EF Core <see cref="IHabitQueries"/> (data-model.md section 1 "Lists"). Both lists are newest
/// first (<c>created_at DESC, id DESC</c>), and the search is a case-insensitive <c>ILIKE</c> with
/// <c>%</c>, <c>_</c> and <c>\</c> escaped, so they match literally.
/// </summary>
public sealed class HabitQueries : IHabitQueries
{
    #region Constants and fields

    /// <summary>The request's context.</summary>
    private readonly HabitDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="db">The request's context.</param>
    public HabitQueries(HabitDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<PagedResponse<HabitView>> ListOwnAsync(
        Guid ownerId, HabitListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var statuses = filter.Statuses.Select(s => s.Value).ToList();
        var rows = Filtered(Rows().Where(r => r.OwnerId == ownerId && statuses.Contains(r.Status)), filter);

        var total = await rows.CountAsync(cancellationToken);
        var items = await Paged(rows, page)
            .Select(r => new HabitView(
                r.Id, r.Name, r.Description, r.ActivityType, r.Visibility, r.Status, r.CreatedAt, r.CompletedOn, r.ArchivedAt, true))
            .ToListAsync(cancellationToken);
        return new PagedResponse<HabitView>(items, page.Page, page.Size, total);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<TeamHabitView>> ListTeamAsync(
        HabitCaller caller, HabitListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var shared = Visibility.TeamShared.Value;
        var active = HabitStatus.Active.Value;
        var completed = HabitStatus.Completed.Value;
        var rows = Filtered(
            Rows().Where(r => r.TeamId == caller.TeamId
                && r.Visibility == shared
                && (r.Status == active || r.Status == completed)
                && r.OwnerId != caller.UserId),
            filter);

        var total = await rows.CountAsync(cancellationToken);
        var items = await Paged(rows, page)
            .Select(r => new TeamHabitView(r.Id, r.Name, r.Description, r.ActivityType, r.Status))
            .ToListAsync(cancellationToken);
        return new PagedResponse<TeamHabitView>(items, page.Page, page.Size, total);
    }

    /// <summary>Escapes <c>\</c>, <c>%</c> and <c>_</c>, so the search text matches literally in <c>ILIKE</c>.</summary>
    /// <param name="search">The search text.</param>
    /// <returns>The escaped text, for use between <c>%</c> wildcards.</returns>
    public static string EscapeLike(string search)
    {
        ArgumentNullException.ThrowIfNull(search);
        return search.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
    }

    #endregion

    #region Private methods

    /// <summary>Every row of <c>habits</c> as plain values.</summary>
    private IQueryable<HabitRow> Rows() => _db.Database.SqlQuery<HabitRow>(
        $"""
        SELECT id AS "Id", owner_id AS "OwnerId", team_id AS "TeamId", name AS "Name", description AS "Description",
               activity_type AS "ActivityType", visibility AS "Visibility", status AS "Status",
               created_at AS "CreatedAt", completed_on AS "CompletedOn", archived_at AS "ArchivedAt"
        FROM habits
        """);

    /// <summary>Applies the activity type and search filters.</summary>
    private static IQueryable<HabitRow> Filtered(IQueryable<HabitRow> rows, HabitListFilter filter)
    {
        if (filter.ActivityType is { } type)
        {
            var value = type.Value;
            rows = rows.Where(r => r.ActivityType == value);
        }

        if (filter.Search is { } search)
        {
            var pattern = $"%{EscapeLike(search)}%";
            rows = rows.Where(r => EF.Functions.ILike(r.Name, pattern, "\\"));
        }

        return rows;
    }

    /// <summary>One page, newest first.</summary>
    private static IQueryable<HabitRow> Paged(IQueryable<HabitRow> rows, PageRequest page) => rows
        .OrderByDescending(r => r.CreatedAt)
        .ThenByDescending(r => r.Id)
        .Skip(page.Skip)
        .Take(page.Size);

    #endregion
}
