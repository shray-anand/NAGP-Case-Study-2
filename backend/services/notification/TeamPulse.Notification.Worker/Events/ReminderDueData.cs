using System.Text.Json;

namespace TeamPulse.Notification.Events;

/// <summary>
/// The <c>data</c> of <c>ReminderDue</c>, mirroring <c>contracts/events/reminder-due.schema.json</c>
/// (research R4, R10). The run is for the UTC date of <see cref="ScheduledAt"/>.
/// </summary>
/// <param name="ScheduledAt">When the schedule fired, or the chosen day at the schedule's time for a local run.</param>
public sealed record ReminderDueData(DateTimeOffset ScheduledAt)
{
    #region Properties

    /// <summary>The day the run reminds about: the UTC date of <see cref="ScheduledAt"/> (data-model.md section 7).</summary>
    public DateOnly Day => DateOnly.FromDateTime(ScheduledAt.UtcDateTime);

    #endregion

    #region Public methods

    /// <summary>Reads and checks <paramref name="data"/>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem, naming the path and the check; null when valid.</param>
    /// <returns>The data, or null after a problem.</returns>
    public static ReminderDueData? Read(JsonElement data, out string? problem)
    {
        var reader = new StrictObject(data, "data");
        var result = new ReminderDueData(reader.DateTime("scheduledAt"));
        reader.RejectUndeclared();
        problem = reader.FirstProblem;
        return problem is null ? result : null;
    }

    #endregion
}
