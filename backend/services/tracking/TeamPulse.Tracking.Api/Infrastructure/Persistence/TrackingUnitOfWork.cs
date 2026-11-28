using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Application.IntegrationEvents;
using TeamPulse.Tracking.Domain.Entries;
using TeamPulse.Tracking.Infrastructure.Persistence.Configurations;

namespace TeamPulse.Tracking.Infrastructure.Persistence;

/// <summary>
/// The EF Core unit of work over <see cref="TrackingDbContext"/> (research R3, R9). A save drains the
/// tracked entries' domain events through <see cref="IntegrationEventMapper"/> into the outbox, so the
/// entry and its <c>ActivityLogged</c> are one transaction (FR-022), then wakes the publisher. A lost
/// race surfaces as <see cref="DuplicateKeyException"/> or <see cref="ConcurrencyConflictException"/>.
/// </summary>
public sealed class TrackingUnitOfWork : ITrackingUnitOfWork
{
    #region Constants and fields

    /// <summary>The request's context, shared with the repository and the outbox.</summary>
    private readonly TrackingDbContext _db;

    /// <summary>Records the integration events.</summary>
    private readonly IOutbox _outbox;

    /// <summary>Wakes the publisher after commit.</summary>
    private readonly OutboxSignal _signal;

    #endregion

    #region Constructors

    /// <summary>Creates the unit of work.</summary>
    /// <param name="db">The request's context, shared with the repository and the outbox.</param>
    /// <param name="outbox">Records the integration events.</param>
    /// <param name="signal">Wakes the publisher after commit.</param>
    public TrackingUnitOfWork(TrackingDbContext db, IOutbox outbox, OutboxSignal signal)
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
            throw new ConcurrencyConflictException("Another request changed the entry after it was loaded.", e);
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation(ActivityEntryConfiguration.HabitDayIndexName))
        {
            throw new DuplicateKeyException("The day already has an entry.", e);
        }

        if (recorded > 0)
        {
            _signal.Pulse();
        }
    }

    /// <inheritdoc />
    public void Reset() => _db.ChangeTracker.Clear();

    #endregion

    #region Private methods

    /// <summary>Adds an outbox message for every pending domain event and clears them; returns how many.</summary>
    private int RecordDomainEvents()
    {
        var count = 0;
        foreach (var entry in _db.ChangeTracker.Entries<ActivityEntry>().ToList())
        {
            foreach (var domainEvent in entry.Entity.DomainEvents)
            {
                var integrationEvent = IntegrationEventMapper.Map(domainEvent);
                _outbox.Add(integrationEvent.DetailType, integrationEvent.SchemaVersion, integrationEvent.Data);
                count++;
            }

            entry.Entity.ClearDomainEvents();
        }

        return count;
    }

    #endregion
}
