using System.Text.Json;
using System.Text.RegularExpressions;

namespace TeamPulse.Notification.Events;

/// <summary>The <c>data</c> of <c>BadgeAwarded</c>, mirroring <c>contracts/events/badge-awarded.schema.json</c> (research R4).</summary>
/// <param name="UserId">The member who earned the badge.</param>
/// <param name="BadgeId">The badge's slug, for example <c>first-step</c>.</param>
public sealed partial record BadgeAwardedData(Guid UserId, string BadgeId)
{
    #region Public methods

    /// <summary>Reads and checks <paramref name="data"/>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem, naming the path and the check; null when valid.</param>
    /// <returns>The data, or null after a problem.</returns>
    public static BadgeAwardedData? Read(JsonElement data, out string? problem)
    {
        var reader = new StrictObject(data, "data");
        var result = new BadgeAwardedData(reader.Uuid("userId"), reader.Pattern("badgeId", BadgeIdPattern()));
        reader.RejectUndeclared();
        problem = reader.FirstProblem;
        return problem is null ? result : null;
    }

    #endregion

    #region Private methods

    /// <summary>The schema's pattern for a badge slug.</summary>
    [GeneratedRegex("^[a-z0-9-]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex BadgeIdPattern();

    #endregion
}
