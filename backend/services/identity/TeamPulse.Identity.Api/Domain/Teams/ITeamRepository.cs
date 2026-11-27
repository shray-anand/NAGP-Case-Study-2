namespace TeamPulse.Identity.Domain.Teams;

/// <summary>Loads and adds <see cref="Team"/> aggregates. Changes are saved by the unit of work.</summary>
public interface ITeamRepository
{
    #region Public methods

    /// <summary>Whether a team with ID <paramref name="id"/> exists.</summary>
    /// <param name="id">The team ID.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>True when it exists.</returns>
    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The team whose name equals <paramref name="name"/> ignoring case and surrounding spaces.</summary>
    /// <param name="name">A team name.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The team, or null.</returns>
    Task<Team?> FindByNameAsync(string name, CancellationToken cancellationToken);

    /// <summary>Adds a new team, inserted at the next save.</summary>
    /// <param name="team">The team.</param>
    void Add(Team team);

    #endregion
}
