using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Application.Entries.Models;
using TeamPulse.Tracking.Domain.Entries;
using TeamPulse.Tracking.Infrastructure.Persistence;

namespace TeamPulse.Tracking.Infrastructure.Queries;

/// <summary>
/// The EF Core <see cref="IEntryQueries"/> (data-model.md section 2 "Lists"): LINQ over the
/// <see cref="ActivityEntry"/> aggregates, read without tracking, always <c>owner_id = sub</c>, ordered
/// by <c>activity_date DESC, habit_id, id</c>.
/// </summary>
public sealed class EntryQueries : IEntryQueries
{
    #region Constants and fields

    /// <summary>The request's context.</summary>
    private readonly TrackingDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the queries.</summary>
    /// <param name="db">The request's context.</param>
    public EntryQueries(TrackingDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<PagedResponse<ActivityEntryModel>> ListAsync(
        Guid ownerId, EntryListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var entries = _db.ActivityEntries.AsNoTracking()
            .Where(e => e.OwnerId == ownerId && e.ActivityDate >= filter.From && e.ActivityDate <= filter.To);
        if (filter.HabitId is { } habitId)
        {
            entries = entries.Where(e => e.HabitId == habitId);
        }

        if (filter.ActivityType is { } type)
        {
            entries = entries.Where(e => e.ActivityType == type);
        }

        if (filter.Status is { } status)
        {
            entries = entries.Where(e => e.Status == status);
        }

        var total = await entries.CountAsync(cancellationToken);
        var items = await entries
            .OrderByDescending(e => e.ActivityDate)
            .ThenBy(e => e.HabitId)
            .ThenBy(e => e.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(cancellationToken);
        return new PagedResponse<ActivityEntryModel>(items.Select(ActivityEntryModel.From).ToList(), page.Page, page.Size, total);
    }

    #endregion
}
