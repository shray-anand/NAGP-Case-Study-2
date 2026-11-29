using Microsoft.EntityFrameworkCore;
using TeamPulse.Habits.Domain.Habits;
using TeamPulse.Habits.Infrastructure.Persistence;

namespace TeamPulse.Habits.Infrastructure.Repositories;

/// <summary>The EF Core <see cref="IHabitRepository"/>.</summary>
public sealed class HabitRepository : IHabitRepository
{
    #region Constants and fields

    /// <summary>The request's context, shared with the unit of work.</summary>
    private readonly HabitDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the repository.</summary>
    /// <param name="db">The request's context, shared with the unit of work.</param>
    public HabitRepository(HabitDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<Habit?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Habits.FirstOrDefaultAsync(h => h.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<int> CountActiveAsync(Guid ownerId, CancellationToken cancellationToken) =>
        _db.Habits.CountAsync(h => h.OwnerId == ownerId && h.Status == HabitStatus.Active, cancellationToken);

    /// <inheritdoc />
    public void Add(Habit habit) => _db.Habits.Add(habit);

    #endregion
}
