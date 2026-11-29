namespace TeamPulse.Tracking.Application.Abstractions;

/// <summary>How Habit answered the lookup (research R10 outcome table).</summary>
public enum HabitLookupOutcome
{
    /// <summary><c>200</c>: the habit, as the caller sees it.</summary>
    Found,

    /// <summary><c>404</c>: no such habit, or one the caller can't see.</summary>
    NotFound,

    /// <summary><c>401</c>: the caller's token expired between the two checks.</summary>
    Unauthorized,

    /// <summary>A timeout, a refused connection or a server error: nothing can be stored now.</summary>
    Unavailable,
}
