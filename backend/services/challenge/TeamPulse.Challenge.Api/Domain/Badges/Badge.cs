namespace TeamPulse.Challenges.Domain.Badges;

/// <summary>
/// One badge of the catalog (FR-022, data-model.md section 11 <c>Badge</c> and <c>BadgeRule</c>). Only
/// <see cref="Id"/> travels in events and the progress store; the name and description live only in
/// <c>badges.json</c> (FR-032).
/// </summary>
/// <param name="Id">The slug, <c>^[a-z0-9-]{1,40}$</c>.</param>
/// <param name="Name">The display name, at most 40 characters.</param>
/// <param name="Description">What it asks for, at most 120 characters.</param>
/// <param name="RuleKind">The rule kind <c>challenge-processor</c> evaluates, for example <c>firstDoneDay</c>.</param>
/// <param name="Days">The threshold of a <c>longestStreakAtLeast</c> rule, or null.</param>
public sealed record Badge(string Id, string Name, string Description, string RuleKind, int? Days);
