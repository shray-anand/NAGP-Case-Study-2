using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Application.Abstractions;

/// <summary>The result of asking Habit about one habit with the caller's own token (research R10). Never an HTTP type.</summary>
/// <param name="Outcome">How Habit answered.</param>
/// <param name="Habit">The habit, when found.</param>
/// <param name="FailureKind">Why it was unavailable: <c>timeout</c>, <c>unreachable</c> or <c>status_5xx</c>.</param>
public sealed record HabitLookupResult(HabitLookupOutcome Outcome, TrackedHabit? Habit, string? FailureKind)
{
    #region Constants and fields

    /// <summary>The call timed out.</summary>
    public const string Timeout = "timeout";

    /// <summary>The connection failed.</summary>
    public const string Unreachable = "unreachable";

    /// <summary>Habit answered with a server error or an answer this service can't use.</summary>
    public const string ServerError = "status_5xx";

    #endregion

    #region Properties

    /// <summary>Habit answered <c>404</c>.</summary>
    public static HabitLookupResult NotFound { get; } = new(HabitLookupOutcome.NotFound, null, null);

    /// <summary>Habit answered <c>401</c>.</summary>
    public static HabitLookupResult Unauthorized { get; } = new(HabitLookupOutcome.Unauthorized, null, null);

    #endregion

    #region Public methods

    /// <summary>Habit answered with the habit.</summary>
    /// <param name="habit">What Habit said about the habit, as the caller sees it.</param>
    /// <returns>The result.</returns>
    public static HabitLookupResult Found(TrackedHabit habit) => new(HabitLookupOutcome.Found, habit, null);

    /// <summary>Habit couldn't be used.</summary>
    /// <param name="kind"><see cref="Timeout"/>, <see cref="Unreachable"/> or <see cref="ServerError"/>.</param>
    /// <returns>The result.</returns>
    public static HabitLookupResult Unavailable(string kind) => new(HabitLookupOutcome.Unavailable, null, kind);

    #endregion
}
