using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Application.IntegrationEvents;
using TeamPulse.Challenges.Domain.Common;
using TeamPulse.Challenges.Infrastructure.Persistence.Configurations;

namespace TeamPulse.Challenges.Infrastructure.Persistence;

/// <summary>
/// The EF Core unit of work over <see cref="ChallengeDbContext"/> (research R2). A save drains the tracked
/// aggregates' domain events through <see cref="IntegrationEventMapper"/> into the outbox, so an
/// enrollment and its <c>ChallengeJoined</c> are one <c>SaveChanges</c>, one transaction (FR-006). The
/// publisher is woken once the change is committed. The two constraints that decide join races become
/// application exceptions.
/// </summary>
public sealed class ChallengeUnitOfWork : IChallengeUnitOfWork
{
    #region Constants and fields

    /// <summary>The request's context, shared with the repositories and the outbox.</summary>
    private readonly ChallengeDbContext _db;

    /// <summary>Records the integration events.</summary>
    private readonly IOutbox _outbox;

    /// <summary>Wakes the publisher after commit.</summary>
    private readonly OutboxSignal _signal;

    #endregion

    #region Constructors

    /// <summary>Creates the unit of work.</summary>
    /// <param name="db">The request's context, shared with the repositories and the outbox.</param>
    /// <param name="outbox">Records the integration events.</param>
    /// <param name="signal">Wakes the publisher after commit.</param>
    public ChallengeUnitOfWork(ChallengeDbContext db, IOutbox outbox, OutboxSignal signal)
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
        catch (DbUpdateException e) when (e.IsUniqueViolation(EnrollmentConfiguration.UniqueIndexName))
        {
            throw new DuplicateEnrollmentException("The member had already joined the challenge.", e);
        }
        catch (DbUpdateException e) when (e.IsForeignKeyViolation(EnrollmentConfiguration.ChallengeForeignKeyName))
        {
            throw new MissingChallengeException("The challenge was deleted before the enrollment was saved.", e);
        }

        if (recorded > 0)
        {
            _signal.Pulse();
        }
    }

    #endregion

    #region Private methods

    /// <summary>Adds an outbox message for every pending domain event and clears them; returns how many.</summary>
    private int RecordDomainEvents()
    {
        var count = 0;
        foreach (var entry in _db.ChangeTracker.Entries<AggregateRoot>().ToList())
        {
            var aggregate = entry.Entity;
            foreach (var domainEvent in aggregate.DomainEvents)
            {
                var integrationEvent = IntegrationEventMapper.Map(domainEvent);
                _outbox.Add(integrationEvent.DetailType, integrationEvent.SchemaVersion, integrationEvent.Data);
                count++;
            }

            aggregate.ClearDomainEvents();
        }

        return count;
    }

    #endregion
}
