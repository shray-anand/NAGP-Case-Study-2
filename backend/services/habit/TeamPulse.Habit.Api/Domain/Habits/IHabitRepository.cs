namespace TeamPulse.Habits.Domain.Habits;

/// <summary>Loads and adds <see cref="Habit"/> aggregates. Changes are saved by the unit of work.</summary>
public interface IHabitRepository
{
    #region Public methods

    /// <summary>The habit with ID <paramref name="id"/>, tracked for changes, whoever owns it. Access is decided afterwards.</summary>
    /// <param name="id">The habit ID.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The habit, or null.</returns>
    Task<Habit?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>How many active habits <paramref name="ownerId"/> has (FR-008).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The count.</returns>
    Task<int> CountActiveAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Adds a new habit, inserted at the next save.</summary>
    /// <param name="habit">The habit.</param>
    void Add(Habit habit);

    #endregion
}
