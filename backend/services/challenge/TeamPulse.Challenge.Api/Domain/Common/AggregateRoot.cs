namespace TeamPulse.Challenges.Domain.Common;

/// <summary>
/// The base of every aggregate root (system design section 3.1): it collects the domain events the
/// aggregate raises, which the unit of work drains into the outbox in the same transaction as the
/// change (research R3).
/// </summary>
public abstract class AggregateRoot
{
    #region Constants and fields

    /// <summary>The domain events raised since the last save.</summary>
    private readonly List<IDomainEvent> _domainEvents = [];

    #endregion

    #region Properties

    /// <summary>The domain events raised since the last save, in order.</summary>
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    #endregion

    #region Public methods

    /// <summary>Forgets the raised events once the unit of work has recorded them.</summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    #endregion

    #region Protected methods

    /// <summary>Records that something happened to the aggregate.</summary>
    /// <param name="domainEvent">The event.</param>
    protected void Raise(IDomainEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        _domainEvents.Add(domainEvent);
    }

    #endregion
}
