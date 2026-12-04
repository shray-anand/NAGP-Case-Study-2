namespace TeamPulse.Challenges.Application.Badges.Models;

/// <summary>One catalog badge with the caller's earned date (FR-024).</summary>
/// <param name="BadgeId">The badge's slug.</param>
/// <param name="Name">The display name.</param>
/// <param name="Description">What it asks for.</param>
/// <param name="EarnedOn">The day the caller earned it, or null when they haven't.</param>
public sealed record BadgeModel(string BadgeId, string Name, string Description, DateOnly? EarnedOn);
