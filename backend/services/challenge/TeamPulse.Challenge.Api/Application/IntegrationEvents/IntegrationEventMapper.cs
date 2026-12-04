using TeamPulse.Challenges.Domain.Common;
using TeamPulse.Challenges.Domain.Enrollments.Events;

namespace TeamPulse.Challenges.Application.IntegrationEvents;

/// <summary>
/// Turns each domain event into its integration event, one to one (data-model.md section 14). The
/// mapping is an application decision, so it lives here and not in the outbox. Only joining publishes:
/// creating and deleting a challenge publish nothing (clarification Q4).
/// </summary>
public static class IntegrationEventMapper
{
    #region Constants and fields

    /// <summary>The schema version of <c>ChallengeJoined</c>.</summary>
    public const int SchemaVersion = 1;

    #endregion

    #region Public methods

    /// <summary>The integration event for <paramref name="domainEvent"/>.</summary>
    /// <param name="domainEvent">A Challenge domain event.</param>
    /// <returns>The integration event.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The event has no integration event.</exception>
    public static IntegrationEvent Map(IDomainEvent domainEvent) => domainEvent switch
    {
        MemberJoined e => new IntegrationEvent(
            "ChallengeJoined",
            SchemaVersion,
            new ChallengeJoinedData(e.ChallengeId, e.UserId, e.TeamId, e.ActivityType.Value, e.StartDate, e.EndDate, e.Target, e.JoinedOn)),
        _ => throw new ArgumentOutOfRangeException(nameof(domainEvent), domainEvent?.GetType().Name, "No integration event for this domain event."),
    };

    #endregion
}
