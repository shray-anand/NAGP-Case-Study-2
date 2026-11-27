using Microsoft.EntityFrameworkCore;
using TeamPulse.Identity.Domain.Users;
using TeamPulse.Identity.Infrastructure.Persistence;

namespace TeamPulse.Identity.Infrastructure.Repositories;

/// <summary>The EF Core <see cref="IUserRepository"/>.</summary>
public sealed class UserRepository : IUserRepository
{
    #region Constants and fields

    /// <summary>The request's context, shared with the unit of work.</summary>
    private readonly IdentityDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the repository.</summary>
    /// <param name="db">The request's context, shared with the unit of work.</param>
    public UserRepository(IdentityDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<User?> FindByEmailAsync(EmailAddress email, CancellationToken cancellationToken) =>
        _db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

    /// <inheritdoc />
    public Task<bool> EmailExistsAsync(EmailAddress email, CancellationToken cancellationToken) =>
        _db.Users.AnyAsync(u => u.Email == email, cancellationToken);

    /// <inheritdoc />
    public Task<int> CountOtherActiveAdministratorsAsync(Guid userId, CancellationToken cancellationToken) =>
        _db.Users.CountAsync(
            u => u.Id != userId && u.Role == UserRole.Admin && u.Status == AccountStatus.Active, cancellationToken);

    /// <inheritdoc />
    public void Add(User user) => _db.Users.Add(user);

    #endregion
}
