using System.Text.Json;

namespace TeamPulse.Challenges.Application.Challenges.Commands;

/// <summary>Create a challenge: the raw request values, validated by <see cref="CreateChallengeHandler"/> (data-model.md section 13).</summary>
/// <param name="Today">The raw <c>today</c>: the administrator's calendar day.</param>
/// <param name="Name">The raw name.</param>
/// <param name="Description">The raw description; empty or null means none.</param>
/// <param name="ActivityType">The raw activity type.</param>
/// <param name="StartDate">The raw start date.</param>
/// <param name="EndDate">The raw end date.</param>
/// <param name="Target">The raw target as sent: a whole number when valid.</param>
public sealed record CreateChallengeCommand(
    string? Today, string? Name, string? Description, string? ActivityType, string? StartDate, string? EndDate, JsonElement? Target);
