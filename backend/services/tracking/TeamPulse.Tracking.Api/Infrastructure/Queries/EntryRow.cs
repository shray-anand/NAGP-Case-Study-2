namespace TeamPulse.Tracking.Infrastructure.Queries;

/// <summary>One <c>activity_entries</c> row as plain values, for the read side.</summary>
public sealed class EntryRow
{
    #region Properties

    /// <summary><c>id</c>.</summary>
    public Guid Id { get; set; }

    /// <summary><c>owner_id</c>. Used for filtering only, never returned.</summary>
    public Guid OwnerId { get; set; }

    /// <summary><c>habit_id</c>.</summary>
    public Guid HabitId { get; set; }

    /// <summary><c>activity_type</c>.</summary>
    public string ActivityType { get; set; } = string.Empty;

    /// <summary><c>activity_date</c>.</summary>
    public DateOnly ActivityDate { get; set; }

    /// <summary><c>status</c>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary><c>previous_status</c>.</summary>
    public string? PreviousStatus { get; set; }

    /// <summary><c>updated_at</c>.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    #endregion
}
