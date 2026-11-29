using System.Globalization;
using TeamPulse.Tracking.Domain.Common;
using TeamPulse.Tracking.Domain.Entries.Events;

namespace TeamPulse.Tracking.Application.IntegrationEvents;

/// <summary>Turns each domain event into its integration event, one to one (data-model.md section 5, research R3).</summary>
public static class IntegrationEventMapper
{
    #region Constants and fields

    /// <summary>The schema version of <c>ActivityLogged</c> in this slice.</summary>
    public const int SchemaVersion = 1;

    #endregion

    #region Public methods

    /// <summary>The integration event for <paramref name="domainEvent"/>.</summary>
    /// <param name="domainEvent">A Tracking domain event.</param>
    /// <returns>The integration event.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The event has no integration event.</exception>
    public static IntegrationEvent Map(IDomainEvent domainEvent) => domainEvent switch
    {
        ActivityEntryChanged e => new IntegrationEvent(
            "ActivityLogged",
            SchemaVersion,
            new ActivityLoggedData(
                e.EntryId,
                e.HabitId,
                e.OwnerId,
                e.TeamId,
                e.ActivityType.Value,
                e.Status.Value,
                e.PreviousStatus?.Value,
                e.ActivityDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))),
        _ => throw new ArgumentOutOfRangeException(nameof(domainEvent), domainEvent?.GetType().Name, "No integration event for this domain event."),
    };

    #endregion
}
