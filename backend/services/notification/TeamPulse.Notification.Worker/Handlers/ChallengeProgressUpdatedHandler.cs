using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Rules;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Handlers;

/// <summary>
/// <c>ChallengeProgressUpdated</c>: when a team of at least <see cref="Milestones.MinimumGroupSize"/>
/// reaches a progress milestone not announced yet, one <c>team-milestone</c> to each recorded
/// participant (FR-018 to FR-020, research R8). The group size is checked first: for a smaller team
/// nothing is read, written or delivered, so no state about it exists and a team that later reaches
/// three announces only its highest milestone then.
/// </summary>
public sealed class ChallengeProgressUpdatedHandler : IEventHandler
{
    #region Constants and fields

    /// <summary>The participants.</summary>
    private readonly Participants _participants;

    /// <summary>Announces each milestone once.</summary>
    private readonly NotificationDeliverer _deliverer;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="participants">The participants.</param>
    /// <param name="deliverer">Announces each milestone once.</param>
    public ChallengeProgressUpdatedHandler(Participants participants, NotificationDeliverer deliverer)
    {
        ArgumentNullException.ThrowIfNull(participants);
        ArgumentNullException.ThrowIfNull(deliverer);
        _participants = participants;
        _deliverer = deliverer;
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public IReadOnlyList<(string Source, string DetailType)> Handles { get; } = [(EventCatalog.ChallengeSource, "ChallengeProgressUpdated")];

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var data = message.DataAs<ChallengeProgressUpdatedData>();
        if (Milestones.ForTeam(data.PercentComplete, data.Participants) is not { } milestone)
        {
            return ProcessingOutcome.Unchanged;
        }

        var result = await _deliverer.DeliverMilestoneAsync(
            MilestoneRecords.TeamKey(data.ChallengeId, data.TeamId),
            milestone,
            async cancel =>
            {
                var members = await _participants.ListAsync(data.ChallengeId, data.TeamId, cancel);
                return [.. members.Select(member => NotificationEntry.TeamMilestone(message, member, data, milestone))];
            },
            cancellationToken);
        return result == DeliveryResult.Delivered ? ProcessingOutcome.Applied : ProcessingOutcome.Duplicate;
    }

    #endregion
}
