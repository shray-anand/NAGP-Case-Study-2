namespace TeamPulse.Tracking.Application.Entries.Commands;

/// <summary>Log one day of one habit: the raw request values, validated by <see cref="LogActivityHandler"/>.</summary>
/// <param name="HabitId">The habit.</param>
/// <param name="ActivityDate">The raw <c>YYYY-MM-DD</c> day.</param>
/// <param name="Status">The raw status: done or missed.</param>
public sealed record LogActivityCommand(Guid HabitId, string? ActivityDate, string? Status);
