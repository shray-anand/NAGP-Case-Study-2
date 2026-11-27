namespace TeamPulse.Identity.Data;

/// <summary>A team (data-model.md section 1, table <c>teams</c>). Teams can't be renamed or deleted.</summary>
public sealed class Team
{
    public Guid Id { get; set; }

    /// <summary>As entered, after trimming. 1 to 60 characters.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary><see cref="Name"/> trimmed and lower-cased. Unique, so names are unique ignoring case.</summary>
    public string NormalizedName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public static string Normalize(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Trim().ToLowerInvariant();
    }

    public static Team Create(string name, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = name.Trim(),
        NormalizedName = Normalize(name),
        CreatedAt = now,
    };
}
