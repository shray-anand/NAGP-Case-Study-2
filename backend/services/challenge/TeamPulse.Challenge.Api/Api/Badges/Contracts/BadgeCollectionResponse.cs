using TeamPulse.Challenges.Application.Badges.Models;

namespace TeamPulse.Challenges.Api.Badges.Contracts;

/// <summary><c>BadgeCollection</c> in the contract: the catalog with the caller's own earned dates (FR-024).</summary>
/// <param name="Badges">Every badge, in catalog order.</param>
public sealed record BadgeCollectionResponse(IReadOnlyList<BadgeResponse> Badges)
{
    #region Public methods

    /// <summary>The response for <paramref name="collection"/>.</summary>
    /// <param name="collection">The use case's model.</param>
    /// <returns>The response.</returns>
    public static BadgeCollectionResponse From(BadgeCollectionModel collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        return new BadgeCollectionResponse(collection.Badges.Select(BadgeResponse.From).ToList());
    }

    #endregion
}
