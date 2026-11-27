namespace TeamPulse.Identity.Domain.Users;

/// <summary>Loads and adds <see cref="User"/> aggregates. Changes are saved by the unit of work.</summary>
public interface IUserRepository
{
    #region Public methods

    /// <summary>The account with ID <paramref name="id"/>, tracked for changes.</summary>
    /// <param name="id">The account ID.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The account, or null.</returns>
    Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The account with address <paramref name="email"/>, tracked for changes.</summary>
    /// <param name="email">The address.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The account, or null.</returns>
    Task<User?> FindByEmailAsync(EmailAddress email, CancellationToken cancellationToken);

    /// <summary>Whether any account, of any role or status, uses <paramref name="email"/>.</summary>
    /// <param name="email">The address.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>True when the address is taken.</returns>
    Task<bool> EmailExistsAsync(EmailAddress email, CancellationToken cancellationToken);

    /// <summary>
    /// Active administrators other than <paramref name="userId"/>. Count it while holding the
    /// administrator-change lock, so two concurrent changes can't both see one remaining.
    /// </summary>
    /// <param name="userId">The account being changed.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The number of other active administrators.</returns>
    Task<int> CountOtherActiveAdministratorsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Adds a new account, inserted at the next save.</summary>
    /// <param name="user">The account.</param>
    void Add(User user);

    #endregion
}
