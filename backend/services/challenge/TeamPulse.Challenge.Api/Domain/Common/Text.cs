namespace TeamPulse.Challenges.Domain.Common;

/// <summary>Text measurements shared by the value rules (data-model.md section 1).</summary>
public static class Text
{
    #region Public methods

    /// <summary>Length in Unicode scalar values, so an emoji counts once.</summary>
    /// <param name="value">The text to measure.</param>
    /// <returns>The number of scalar values.</returns>
    public static int ScalarLength(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var count = 0;
        foreach (var _ in value.EnumerateRunes())
        {
            count++;
        }

        return count;
    }

    /// <summary>Whether <paramref name="value"/> is trimmed, not empty and at most <paramref name="maxLength"/> scalar values.</summary>
    /// <param name="value">The text to check.</param>
    /// <param name="maxLength">The largest allowed length.</param>
    /// <returns>True when the text is valid.</returns>
    public static bool IsTrimmedWithin(string? value, int maxLength) =>
        !string.IsNullOrEmpty(value) && value.Trim().Length == value.Length && ScalarLength(value) <= maxLength;

    #endregion
}
