using System.Text.RegularExpressions;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Challenges.Domain.Badges;

namespace TeamPulse.Challenges.Tests.Unit;

/// <summary>
/// The embedded badge catalog (FR-022, data-model.md section 11, research R8): it loads in file order, its
/// IDs are the five of the data model and unique slugs, names and descriptions fit their lengths, and every
/// rule kind is one the badge-rules README lists (the kinds <c>challenge-processor</c> evaluates).
/// </summary>
public sealed partial class BadgeCatalogTests
{
    #region Tests

    /// <summary>The five badges, in display order.</summary>
    [Fact]
    public void The_catalog_loads_in_file_order()
    {
        Assert.Equal(
            ["first-step", "one-week-strong", "thirty-day-habit", "goal-achieved", "challenge-finisher"],
            BadgeCatalog.Default.Badges.Select(b => b.Id));
    }

    /// <summary>IDs are unique slugs; names and descriptions fit.</summary>
    [Fact]
    public void Ids_names_and_descriptions_follow_the_rules()
    {
        var badges = BadgeCatalog.Default.Badges;

        Assert.Equal(badges.Count, badges.Select(b => b.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(badges, b =>
        {
            Assert.Matches(Slug(), b.Id);
            Assert.InRange(b.Name.Length, 1, 40);
            Assert.InRange(b.Description.Length, 1, 120);
        });
    }

    /// <summary>The streak badges have their thresholds.</summary>
    [Fact]
    public void Streak_badges_have_their_thresholds()
    {
        var byId = BadgeCatalog.Default.Badges.ToDictionary(b => b.Id, StringComparer.Ordinal);

        Assert.Equal(("longestStreakAtLeast", 7), (byId["one-week-strong"].RuleKind, byId["one-week-strong"].Days!.Value));
        Assert.Equal(("longestStreakAtLeast", 30), (byId["thirty-day-habit"].RuleKind, byId["thirty-day-habit"].Days!.Value));
        Assert.Equal("firstDoneDay", byId["first-step"].RuleKind);
        Assert.Equal("habitCompleted", byId["goal-achieved"].RuleKind);
        Assert.Equal("challengeTargetReached", byId["challenge-finisher"].RuleKind);
    }

    /// <summary>Every rule kind is one the badge-rules README lists.</summary>
    [Fact]
    public async Task Every_rule_kind_is_documented()
    {
        var readme = await File.ReadAllTextAsync(
            RepositoryPaths.Combine("backend", "services", "challenge", "badge-rules", "README.md"), TestContext.Current.CancellationToken);

        Assert.All(BadgeCatalog.Default.Badges, b => Assert.Contains($"`{b.RuleKind}`", readme, StringComparison.Ordinal));
    }

    /// <summary>The embedded file is the shared one, unchanged.</summary>
    [Fact]
    public async Task The_embedded_file_is_the_shared_one()
    {
        var shared = BadgeCatalog.Parse(await File.ReadAllTextAsync(
            RepositoryPaths.Combine("backend", "services", "challenge", "badge-rules", "badges.json"), TestContext.Current.CancellationToken));

        Assert.Equal(shared.Badges, BadgeCatalog.Default.Badges);
    }

    #endregion

    #region Private methods

    /// <summary>The slug pattern of <c>Badge.id</c>.</summary>
    [GeneratedRegex("^[a-z0-9-]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex Slug();

    #endregion
}
