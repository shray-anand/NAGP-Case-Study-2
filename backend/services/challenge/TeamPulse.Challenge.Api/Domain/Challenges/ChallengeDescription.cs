using TeamPulse.Challenges.Domain.Common;

namespace TeamPulse.Challenges.Domain.Challenges;

/// <summary>
/// A challenge's optional description: trimmed, up to 500 Unicode scalar values (data-model.md section 1
/// <c>Challenge.description</c>).
/// Empty after trimming means none. Never logged or published (FR-032).
/// </summary>
public sealed record ChallengeDescription
{
    #region Constants and fields

    /// <summary>The longest description, in Unicode scalar values.</summary>
    public const int MaxLength = 500;

    #endregion

    #region Constructors

    /// <summary>Wraps a description that already satisfies the rules.</summary>
    private ChallengeDescription(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>The trimmed, non-empty description.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>
    /// Validates <paramref name="raw"/>. Null, empty or blank is valid and means no description.
    /// </summary>
    /// <param name="raw">The raw description.</param>
    /// <param name="description">The description, or null for none.</param>
    /// <returns>True when the trimmed description is at most 500 characters.</returns>
    public static bool TryCreate(string? raw, out ChallengeDescription? description)
    {
        var trimmed = raw?.Trim();
        description = null;
        if (string.IsNullOrEmpty(trimmed))
        {
            return true;
        }

        if (Text.ScalarLength(trimmed) > MaxLength)
        {
            return false;
        }

        description = new ChallengeDescription(trimmed);
        return true;
    }

    /// <summary>The description for <paramref name="raw"/>, or null for none. It must be valid.</summary>
    /// <param name="raw">The raw description.</param>
    /// <returns>The description, or null.</returns>
    /// <exception cref="DomainException">The trimmed description is longer than 500 characters.</exception>
    public static ChallengeDescription? Create(string? raw) =>
        TryCreate(raw, out var description)
            ? description
            : throw new DomainException(DomainRule.InvalidValue, "A challenge description must be at most 500 characters.");

    /// <summary>Hides the description from accidental logging: use <see cref="Value"/> on purpose.</summary>
    /// <returns>A placeholder, never the description.</returns>
    public override string ToString() => nameof(ChallengeDescription);

    #endregion
}
