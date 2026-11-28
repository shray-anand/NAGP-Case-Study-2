namespace TeamPulse.Habits.Infrastructure.Queries;

/// <summary>
/// One <c>habits</c> row as plain values, for the read side. Queries over plain columns can use
/// <c>ILIKE</c> and <c>= ANY</c>, which the value-object conversions of the write model can't.
/// </summary>
public sealed class HabitRow
{
    #region Properties

    /// <summary><c>id</c>.</summary>
    public Guid Id { get; set; }

    /// <summary><c>owner_id</c>. Used for filtering only, never returned.</summary>
    public Guid OwnerId { get; set; }

    /// <summary><c>team_id</c>. Used for filtering only, never returned.</summary>
    public Guid TeamId { get; set; }

    /// <summary><c>name</c>.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary><c>description</c>.</summary>
    public string? Description { get; set; }

    /// <summary><c>activity_type</c>.</summary>
    public string ActivityType { get; set; } = string.Empty;

    /// <summary><c>visibility</c>.</summary>
    public string Visibility { get; set; } = string.Empty;

    /// <summary><c>status</c>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary><c>created_at</c>.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary><c>completed_on</c>.</summary>
    public DateOnly? CompletedOn { get; set; }

    /// <summary><c>archived_at</c>.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }

    #endregion
}
