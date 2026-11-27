using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.Identity.Application.Abstractions;

namespace TeamPulse.Identity.Infrastructure.Persistence;

/// <summary>The EF Core unit of work over <see cref="IdentityDbContext"/>.</summary>
public sealed class IdentityUnitOfWork : IIdentityUnitOfWork
{
    #region Constants and fields

    /// <summary>
    /// The <c>pg_advisory_xact_lock</c> key for administrator changes: "tp-admin" as a 64-bit
    /// integer (research R8).
    /// </summary>
    private const long AdministratorChangeLock = 0x74702D61646D696E;

    /// <summary>The context the repositories share within a request.</summary>
    private readonly IdentityDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the unit of work.</summary>
    /// <param name="db">The context the repositories share within a request.</param>
    public IdentityUnitOfWork(IdentityDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation())
        {
            throw new DuplicateKeyException("A unique email address or team name is already taken.", e);
        }
    }

    /// <inheritdoc />
    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        new Transaction(await _db.Database.BeginTransactionAsync(cancellationToken));

    /// <inheritdoc />
    public async Task AcquireAdministratorChangeLockAsync(CancellationToken cancellationToken) =>
        await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdministratorChangeLock})", cancellationToken);

    #endregion

    #region Nested types

    /// <summary>Adapts an EF Core transaction.</summary>
    /// <param name="inner">The EF Core transaction.</param>
    private sealed class Transaction(IDbContextTransaction inner) : IUnitOfWorkTransaction
    {
        /// <inheritdoc />
        public Task CommitAsync(CancellationToken cancellationToken) => inner.CommitAsync(cancellationToken);

        /// <inheritdoc />
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    #endregion
}
