using Microsoft.EntityFrameworkCore;
using TeamPulse.Tracking.Domain.Entries;
using TeamPulse.Tracking.Infrastructure.Persistence;

namespace TeamPulse.Tracking.Infrastructure.Repositories;

/// <summary>The EF Core <see cref="IActivityEntryRepository"/>.</summary>
public sealed class ActivityEntryRepository : IActivityEntryRepository
{
    #region Constants and fields

    /// <summary>The request's context, shared with the unit of work.</summary>
    private readonly TrackingDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the repository.</summary>
    /// <param name="db">The request's context, shared with the unit of work.</param>
    public ActivityEntryRepository(TrackingDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<ActivityEntry?> FindAsync(Guid habitId, DateOnly activityDate, CancellationToken cancellationToken) =>
        _db.ActivityEntries.FirstOrDefaultAsync(e => e.HabitId == habitId && e.ActivityDate == activityDate, cancellationToken);

    /// <inheritdoc />
    public void Add(ActivityEntry entry) => _db.ActivityEntries.Add(entry);

    #endregion
}
