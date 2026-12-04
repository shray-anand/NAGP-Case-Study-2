using TeamPulse.Challenges.Application.Badges.Models;

namespace TeamPulse.Challenges.Api.Badges.Contracts;

/// <summary><c>Badge</c> in the contract. <paramref name="EarnedOn"/> is written as null when not earned.</summary>
/// <param name="BadgeId">The badge's slug.</param>
/// <param name="Name">The display name.</param>
/// <param name="Description">What it asks for.</param>
/// <param name="EarnedOn">The day the caller earned it, or null.</param>
public sealed record BadgeResponse(string BadgeId, string Name, string Description, DateOnly? EarnedOn)
{
    #region Public methods

    /// <summary>The response for <paramref name="badge"/>.</summary>
    /// <param name="badge">The use case's model.</param>
    /// <returns>The response.</returns>
    public static BadgeResponse From(BadgeModel badge)
    {
        ArgumentNullException.ThrowIfNull(badge);
        return new BadgeResponse(badge.BadgeId, badge.Name, badge.Description, badge.EarnedOn);
    }

    #endregion
}
