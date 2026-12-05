using System.Data;
using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Habits.Application.Abstractions;
using TeamPulse.Habits.Application.IntegrationEvents;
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

    /// <summary>
    /// How often a serializable unit runs before a lost race is reported. Postgres's predicate locks
    /// cover whole index pages, so on a small table members creating habits at the same moment abort
    /// one another although their checks don't overlap; twenty at once need more than five rounds.
    /// </summary>
    public const int MaxSerializableAttempts = 10;

    /// <summary>The base wait between attempts; each retry waits a random multiple of it.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(20);

    /// <summary>The largest multiple of <see cref="RetryDelay"/> a retry waits (about 1.3 s).</summary>
    private const int MaxRetryDelayFactor = 64;

    /// <summary>The request's context, shared with the repository and the outbox.</summary>
    private readonly HabitDbContext _db;

    /// <summary>Records the integration events.</summary>
    private readonly IOutbox _outbox;

    /// <summary>Wakes the publisher after commit.</summary>
    private readonly OutboxSignal _signal;

    /// <summary>Whether a save inside the open transaction recorded events, to signal at its commit.</summary>
    private bool _signalOnCommit;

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
            if (_db.Database.CurrentTransaction is null)
            {
                _signal.Pulse();
            }
            else
            {
                _signalOnCommit = true;
            }
        }
    }

    /// <inheritdoc />
    public async Task<T> ExecuteSerializableAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        for (var attempt = 1; ; attempt++)
        {
            _signalOnCommit = false;
            await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            try
            {
                var result = await operation(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                if (_signalOnCommit)
                {
                    _signal.Pulse();
                }

                return result;
            }
            catch (Exception e) when (e.IsSerializationFailure() && attempt < MaxSerializableAttempts)
            {
                // A concurrent transaction won, or both lost. The failed transaction is rolled back
                // when it is disposed; forget this attempt's changes, wait a random moment that
                // doubles with each attempt so the retries spread out instead of colliding again, and
                // run it again so its reads see the winner's commit.
                _db.ChangeTracker.Clear();
                var ceiling = Math.Min(1 << attempt, MaxRetryDelayFactor);
                await Task.Delay(RetryDelay * Random.Shared.Next(1, ceiling + 1), cancellationToken);
            }
        }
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
}
