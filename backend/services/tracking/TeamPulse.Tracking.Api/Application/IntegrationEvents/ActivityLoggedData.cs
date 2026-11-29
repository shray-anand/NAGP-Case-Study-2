namespace TeamPulse.Tracking.Application.IntegrationEvents;

/// <summary>
/// The <c>data</c> of <c>ActivityLogged</c>, schema version 1 (<c>contracts/events/activity-logged.schema.json</c>,
/// data-model.md section 5). Identifiers and categorical fields only (FR-025). Owned by Event Tracking (D17).
/// </summary>
/// <param name="ActivityId">The entry.</param>
/// <param name="HabitId">The habit.</param>
/// <param name="UserId">The entry's owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">The habit's activity type.</param>
/// <param name="Status">The status after this change.</param>
/// <param name="PreviousStatus">The status before it, written as <c>null</c> for a new entry.</param>
/// <param name="ActivityDate">The member's calendar day, <c>YYYY-MM-DD</c>.</param>
public sealed record ActivityLoggedData(
    Guid ActivityId,
    Guid HabitId,
    Guid UserId,
    Guid TeamId,
    string ActivityType,
    string Status,
    string? PreviousStatus,
    string ActivityDate);
