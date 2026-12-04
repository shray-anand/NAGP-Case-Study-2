using TeamPulse.Challenges.Domain.Badges;

namespace TeamPulse.Challenges.Application.Badges.Models;

/// <summary>The badge catalog in display order with the caller's earned dates (FR-024). Never anyone else's.</summary>
/// <param name="Badges">Every badge, in catalog order.</param>
public sealed record BadgeCollectionModel(IReadOnlyList<BadgeModel> Badges)
{
    #region Public methods

    /// <summary>The catalog with <paramref name="earned"/>'s dates; badges not in the catalog are ignored.</summary>
    /// <param name="catalog">The badge catalog.</param>
    /// <param name="earned">The caller's awards.</param>
    /// <returns>The collection.</returns>
    public static BadgeCollectionModel From(BadgeCatalog catalog, IEnumerable<EarnedBadge> earned)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(earned);
        var dates = earned.GroupBy(e => e.BadgeId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Min(e => e.AwardedOn), StringComparer.Ordinal);
        return new BadgeCollectionModel(catalog.Badges
            .Select(b => new BadgeModel(b.Id, b.Name, b.Description, dates.TryGetValue(b.Id, out var on) ? on : null))
            .ToList());
    }

    #endregion
}
