namespace TeamPulse.Tracking.Infrastructure.Habits;

/// <summary>
/// Where the Habit API is and how long to wait for it (<c>HabitApi__*</c>,
/// specs/003-habits-activity-logging data-model.md section 7, research R10).
/// </summary>
public sealed class HabitApiOptions
{
    #region Constants and fields

    /// <summary>The configuration section.</summary>
    public const string SectionName = "HabitApi";

    /// <summary>The timeout when <c>HabitApi__TimeoutMs</c> isn't set.</summary>
    public const int DefaultTimeoutMs = 3000;

    #endregion

    #region Properties

    /// <summary>The Habit service's base URL, for example <c>http://habit:8080</c>. Required.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>How long one lookup may take, 500 to 10000 ms. There is no retry (research R10).</summary>
    public int TimeoutMs { get; set; } = DefaultTimeoutMs;

    /// <summary><see cref="TimeoutMs"/> as a time span.</summary>
    public TimeSpan Timeout => TimeSpan.FromMilliseconds(TimeoutMs);

    #endregion
}
