using System.Text.Json;

namespace TeamPulse.Challenges.Domain.Badges;

/// <summary>
/// The badge catalog (FR-022, research R8): <c>backend/services/challenge/badge-rules/badges.json</c>,
/// embedded in this assembly, the same file <c>challenge-processor</c> imports. The file's order is the
/// display order. The service only shows the catalog; the processor alone decides awards.
/// </summary>
public sealed class BadgeCatalog
{
    #region Constants and fields

    /// <summary>The embedded resource's fixed name (set in the project file).</summary>
    public const string ResourceName = "TeamPulse.Challenges.BadgeRules.badges.json";

    /// <summary>The catalog, loaded once.</summary>
    private static readonly Lazy<BadgeCatalog> Loaded = new(Load);

    #endregion

    #region Constructors

    /// <summary>Creates the catalog from its badges, in display order.</summary>
    /// <param name="badges">The badges.</param>
    public BadgeCatalog(IReadOnlyList<Badge> badges)
    {
        ArgumentNullException.ThrowIfNull(badges);
        Badges = badges;
    }

    #endregion

    #region Properties

    /// <summary>The embedded catalog.</summary>
    public static BadgeCatalog Default => Loaded.Value;

    /// <summary>Every badge, in display order.</summary>
    public IReadOnlyList<Badge> Badges { get; }

    #endregion

    #region Public methods

    /// <summary>Parses a catalog file: <c>{ "badges": [{ id, name, description, rule: { kind, days? } }] }</c>.</summary>
    /// <param name="json">The file's text.</param>
    /// <returns>The catalog.</returns>
    /// <exception cref="InvalidOperationException">The file doesn't have that shape.</exception>
    public static BadgeCatalog Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("badges", out var badges) || badges.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("The badge catalog has no badges array.");
        }

        var list = new List<Badge>();
        foreach (var badge in badges.EnumerateArray())
        {
            var rule = badge.GetProperty("rule");
            list.Add(new Badge(
                Required(badge, "id"),
                Required(badge, "name"),
                Required(badge, "description"),
                Required(rule, "kind"),
                rule.TryGetProperty("days", out var days) ? days.GetInt32() : null));
        }

        return new BadgeCatalog(list);
    }

    #endregion

    #region Private methods

    /// <summary>Reads the embedded file.</summary>
    private static BadgeCatalog Load()
    {
        using var stream = typeof(BadgeCatalog).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    /// <summary>A required string property.</summary>
    private static string Required(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.GetString() is { Length: > 0 } text
            ? text
            : throw new InvalidOperationException($"A badge has no {name}.");

    #endregion
}
