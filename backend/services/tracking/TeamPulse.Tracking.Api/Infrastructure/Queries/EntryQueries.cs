using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Tracking.Application;
using TeamPulse.Tracking.Infrastructure.Persistence;

namespace TeamPulse.Tracking.Infrastructure.Queries;

/// <summary>
/// The EF Core <see cref="IEntryQueries"/> (data-model.md section 2 "Lists"): always
/// <c>owner_id = sub</c>, ordered by <c>activity_date DESC, habit_id, id</c>.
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
    public async Task<PagedResponse<ActivityEntryView>> ListAsync(
        Guid ownerId, EntryListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var from = filter.From;
        var to = filter.To;
        var rows = Rows().Where(r => r.OwnerId == ownerId && r.ActivityDate >= from && r.ActivityDate <= to);
        if (filter.HabitId is { } habitId)
        {
            rows = rows.Where(r => r.HabitId == habitId);
        }

        if (filter.ActivityType is { } type)
        {
            var value = type.Value;
            rows = rows.Where(r => r.ActivityType == value);
        }

        if (filter.Status is { } status)
        {
            var value = status.Value;
            rows = rows.Where(r => r.Status == value);
        }

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderByDescending(r => r.ActivityDate)
            .ThenBy(r => r.HabitId)
            .ThenBy(r => r.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(r => new ActivityEntryView(r.Id, r.HabitId, r.ActivityType, r.ActivityDate, r.Status, r.PreviousStatus, r.UpdatedAt))
            .ToListAsync(cancellationToken);
        return new PagedResponse<ActivityEntryView>(items, page.Page, page.Size, total);
    }

    #endregion

    #region Private methods

    /// <summary>Every row of <c>activity_entries</c> as plain values.</summary>
    private IQueryable<EntryRow> Rows() => _db.Database.SqlQuery<EntryRow>(
        $"""
        SELECT id AS "Id", owner_id AS "OwnerId", habit_id AS "HabitId", activity_type AS "ActivityType",
               activity_date AS "ActivityDate", status AS "Status", previous_status AS "PreviousStatus",
               updated_at AS "UpdatedAt"
        FROM activity_entries
        """);

    #endregion
}
