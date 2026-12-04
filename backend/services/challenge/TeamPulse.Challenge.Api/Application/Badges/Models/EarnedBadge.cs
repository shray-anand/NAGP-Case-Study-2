namespace TeamPulse.Challenges.Application.Badges.Models;

/// <summary>A badge the caller holds (data-model.md section 8 <c>BadgeAward.badgeId</c> and <c>BadgeAward.awardedOn</c>).</summary>
/// <param name="BadgeId">The badge's slug.</param>
/// <param name="AwardedOn">The day it was earned.</param>
public sealed record EarnedBadge(string BadgeId, DateOnly AwardedOn);
