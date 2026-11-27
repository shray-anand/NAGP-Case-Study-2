namespace TeamPulse.Identity.Application.Accounts;

/// <summary>Read-side queries for accounts. They bypass the aggregates (system design section 3.1).</summary>
public interface IAccountQueries
{
    #region Public methods

    /// <summary>The account with ID <paramref name="id"/>, from the current stored state.</summary>
    /// <param name="id">The account ID.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The account, or null.</returns>
    Task<Account?> FindAsync(Guid id, CancellationToken cancellationToken);

    #endregion
}
