using System.Text.Json;

namespace TeamPulse.Challenges.Api.Challenges.Contracts;

/// <summary>
/// <c>CreateChallengeRequest</c> in the contract. Every field is validated by the handler; the target is
/// taken as raw JSON so that a value that isn't a whole number is a field error, not a binding error.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Description">The description; empty or absent means none.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="StartDate">The first day, <c>YYYY-MM-DD</c>.</param>
/// <param name="EndDate">The last day, <c>YYYY-MM-DD</c>.</param>
/// <param name="Target">The done days each participant aims for.</param>
public sealed record CreateChallengeRequest(
    string? Name, string? Description, string? ActivityType, string? StartDate, string? EndDate, JsonElement? Target);
