namespace TeamPulse.Insight.Application.Validation;

/// <summary>
/// Slice 4's five activity types, in canonical order (<c>ActivityType</c> in habit.yaml and insight.yaml,
/// checked by <c>ActivityTypeListTests</c>). Analytics list every type in this order, or only the
/// filtered one (data-model.md section 9).
/// </summary>
public static class ActivityTypes
{
    #region Properties

    /// <summary>Every activity type, in canonical order.</summary>
    public static IReadOnlyList<string> All { get; } = ["exercise", "hydration", "sleep", "mindfulness", "nutrition"];

    #endregion

    #region Public methods

    /// <summary>Whether <paramref name="value"/> is one of the five types, compared exactly.</summary>
    /// <param name="value">The raw value.</param>
    /// <returns>True for a known type.</returns>
    public static bool IsKnown(string? value) => value is not null && All.Contains(value, StringComparer.Ordinal);

    /// <summary>The selected types: only <paramref name="filter"/>, or all five when it is null.</summary>
    /// <param name="filter">The validated filter, or null for all types.</param>
    /// <returns>The types, in canonical order.</returns>
    public static IReadOnlyList<string> Selected(string? filter) => filter is null ? All : [filter];

    #endregion
}
