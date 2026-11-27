using TeamPulse.Identity.Domain.Common;

namespace TeamPulse.Identity.Domain.Teams;

/// <summary>
/// A team: the aggregate root of the Teams context (data-model.md section 1). Names are unique
/// ignoring case. Teams can't be renamed or deleted.
/// </summary>
public sealed class Team
{
    #region Constants and fields

    /// <summary>The longest team name, in Unicode scalar values.</summary>
    public const int NameMaxLength = 60;

    #endregion

    #region Constructors

    /// <summary>For EF Core materialisation only.</summary>
    private Team()
    {
        Name = null!;
        NormalizedName = null!;
    }

    /// <summary>Creates a team with a valid, trimmed name.</summary>
    private Team(string name, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7();
        Name = name;
        NormalizedName = Normalize(name);
        CreatedAt = now;
    }

    #endregion

    #region Properties

    /// <summary>The team's ID: a UUID v7.</summary>
    public Guid Id { get; private set; }

    /// <summary>As entered, after trimming. 1 to 60 characters.</summary>
    public string Name { get; private set; }

    /// <summary><see cref="Name"/> trimmed and lower-cased. Unique, so names are unique ignoring case.</summary>
    public string NormalizedName { get; private set; }

    /// <summary>When the team was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    #endregion

    #region Public methods

    /// <summary>The form two names are compared in: trimmed and lower-cased.</summary>
    /// <param name="name">A team name.</param>
    /// <returns>The normalised name.</returns>
    public static string Normalize(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Trim().ToLowerInvariant();
    }

    /// <summary>Creates a team (FR-016).</summary>
    /// <param name="name">The name; surrounding spaces are removed.</param>
    /// <param name="now">The creation time.</param>
    /// <returns>The new team.</returns>
    /// <exception cref="DomainException">The trimmed name is empty or longer than 60 characters.</exception>
    public static Team Create(string name, DateTimeOffset now)
    {
        var trimmed = name?.Trim();
        if (!Text.IsTrimmedWithin(trimmed, NameMaxLength))
        {
            throw new DomainException(DomainRule.InvalidValue, "A team name must be 1 to 60 characters.");
        }

        return new Team(trimmed!, now);
    }

    #endregion
}
