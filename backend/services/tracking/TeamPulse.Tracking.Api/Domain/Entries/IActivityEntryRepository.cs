namespace TeamPulse.Tracking.Domain.Entries;

/// <summary>Loads and adds <see cref="ActivityEntry"/> aggregates. Changes are saved by the unit of work.</summary>
public interface IActivityEntryRepository
{
    #region Public methods

    /// <summary>The entry for <paramref name="habitId"/> on <paramref name="activityDate"/>, tracked for changes.</summary>
    /// <param name="habitId">The habit.</param>
    /// <param name="activityDate">The day.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The entry, or null.</returns>
    Task<ActivityEntry?> FindAsync(Guid habitId, DateOnly activityDate, CancellationToken cancellationToken);

    /// <summary>Adds a new entry, inserted at the next save.</summary>
    /// <param name="entry">The entry.</param>
    void Add(ActivityEntry entry);

    #endregion
}
