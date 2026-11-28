using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Habits.Application.Abstractions;
using TeamPulse.Habits.Application.Habits.Models;
using TeamPulse.Habits.Domain.Habits;
using TeamPulse.Habits.Infrastructure.Persistence;

namespace TeamPulse.Habits.Infrastructure.Queries;

/// <summary>
/// The EF Core <see cref="IHabitQueries"/> (data-model.md section 1 "Lists"): LINQ over the
/// <see cref="Habit"/> aggregates, read without tracking. Both lists are newest first
/// (<c>created_at DESC, id DESC</c>), and the search is a case-insensitive <c>ILIKE</c> with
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
    public async Task<PagedResponse<HabitModel>> ListOwnAsync(
        Guid ownerId, HabitListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var statuses = filter.Statuses.ToList();
        var habits = Filtered(_db.Habits.AsNoTracking().Where(h => h.OwnerId == ownerId && statuses.Contains(h.Status)), filter);

        var total = await habits.CountAsync(cancellationToken);
        var items = await Paged(habits, page).ToListAsync(cancellationToken);
        return new PagedResponse<HabitModel>(items.Select(h => HabitModel.From(h, ownedByCaller: true)).ToList(), page.Page, page.Size, total);
    }

    /// <inheritdoc />
    public async Task<PagedResponse<TeamHabitModel>> ListTeamAsync(
        HabitCaller caller, HabitListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var habits = Filtered(
            _db.Habits.AsNoTracking().Where(h => h.TeamId == caller.TeamId
                && h.Visibility == Visibility.TeamShared
                && (h.Status == HabitStatus.Active || h.Status == HabitStatus.Completed)
                && h.OwnerId != caller.UserId),
            filter);

        var total = await habits.CountAsync(cancellationToken);
        var items = await Paged(habits, page).ToListAsync(cancellationToken);
        return new PagedResponse<TeamHabitModel>(items.Select(TeamHabitModel.From).ToList(), page.Page, page.Size, total);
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

    /// <summary>Applies the activity type and search filters.</summary>
    private static IQueryable<Habit> Filtered(IQueryable<Habit> habits, HabitListFilter filter)
    {
        if (filter.ActivityType is { } type)
        {
            habits = habits.Where(h => h.ActivityType == type);
        }

        if (filter.Search is { } search)
        {
            var pattern = $"%{EscapeLike(search)}%";
            habits = habits.Where(h => EF.Functions.ILike(h.Name.Value, pattern, "\\"));
        }

        return habits;
    }

    /// <summary>One page, newest first.</summary>
    private static IQueryable<Habit> Paged(IQueryable<Habit> habits, PageRequest page) => habits
        .OrderByDescending(h => h.CreatedAt)
        .ThenByDescending(h => h.Id)
        .Skip(page.Skip)
        .Take(page.Size);

    #endregion
}
