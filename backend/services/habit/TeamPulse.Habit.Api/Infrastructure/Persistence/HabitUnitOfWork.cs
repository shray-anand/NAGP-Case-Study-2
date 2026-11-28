using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Habits.Application;
using TeamPulse.Habits.Application.Events;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Infrastructure.Persistence;

/// <summary>
/// The EF Core unit of work over <see cref="HabitDbContext"/> (research R3, R7). A save drains the
/// tracked habits' domain events through <see cref="IntegrationEventMapper"/> into the outbox, so the
/// change and its events are one <c>SaveChanges</c>, one transaction (FR-022). The publisher is woken
/// once the change is committed.
/// </summary>
public sealed class HabitUnitOfWork : IHabitUnitOfWork
{
    #region Constants and fields

    /// <summary>The request's context, shared with the repository and the outbox.</summary>
    private readonly HabitDbContext _db;

    /// <summary>Records the integration events.</summary>
    private readonly IOutbox _outbox;

    /// <summary>Wakes the publisher after commit.</summary>
    private readonly OutboxSignal _signal;

    /// <summary>The open transaction, if any; events saved inside it are signalled at its commit.</summary>
    private Transaction? _transaction;

    #endregion

    #region Constructors

    /// <summary>Creates the unit of work.</summary>
    /// <param name="db">The request's context, shared with the repository and the outbox.</param>
    /// <param name="outbox">Records the integration events.</param>
    /// <param name="signal">Wakes the publisher after commit.</param>
    public HabitUnitOfWork(HabitDbContext db, IOutbox outbox, OutboxSignal signal)
    {
        _db = db;
        _outbox = outbox;
        _signal = signal;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        var recorded = RecordDomainEvents();
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException e)
        {
            throw new ConcurrencyConflictException("Another request changed the habit after it was loaded.", e);
        }

        if (recorded > 0)
        {
            if (_transaction is null)
            {
                _signal.Pulse();
            }
            else
            {
                _transaction.SignalOnCommit = true;
            }
        }
    }

    /// <inheritdoc />
    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        _transaction = new Transaction(this, await _db.Database.BeginTransactionAsync(cancellationToken));
        return _transaction;
    }

    /// <inheritdoc />
    public async Task AcquireOwnerLockAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var key = $"habit-owner:{ownerId:D}";
        await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }

    #endregion

    #region Private methods

    /// <summary>Adds an outbox message for every pending domain event and clears them; returns how many.</summary>
    private int RecordDomainEvents()
    {
        var count = 0;
        foreach (var entry in _db.ChangeTracker.Entries<Habit>().ToList())
        {
            var habit = entry.Entity;
            foreach (var domainEvent in habit.DomainEvents)
            {
                var integrationEvent = IntegrationEventMapper.Map(domainEvent);
                _outbox.Add(integrationEvent.DetailType, integrationEvent.SchemaVersion, integrationEvent.Data);
                count++;
            }

            habit.ClearDomainEvents();
        }

        return count;
    }

    #endregion

    #region Nested types

    /// <summary>Adapts an EF Core transaction and signals the publisher after a commit that recorded events.</summary>
    /// <param name="owner">The unit of work that opened it.</param>
    /// <param name="inner">The EF Core transaction.</param>
    private sealed class Transaction(HabitUnitOfWork owner, IDbContextTransaction inner) : IUnitOfWorkTransaction
    {
        /// <summary>Whether a save inside this transaction recorded events.</summary>
        public bool SignalOnCommit { get; set; }

        /// <inheritdoc />
        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            await inner.CommitAsync(cancellationToken);
            if (SignalOnCommit)
            {
                owner._signal.Pulse();
            }
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            owner._transaction = null;
            await inner.DisposeAsync();
        }
    }

    #endregion
}
