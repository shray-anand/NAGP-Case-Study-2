using System.Globalization;
using System.Text.Json;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.Insight.Tests.Unit;

/// <summary>
/// Reads <c>backend/services/insight/analytics-rules/cases.json</c>, the analytics rules' cases written
/// once for both the aggregator and the service (data-model.md section 6, research R5).
/// </summary>
public static class AnalyticsCases
{
    #region Constants and fields

    /// <summary>The parsed file, loaded once.</summary>
    private static readonly Lazy<JsonDocument> Document = new(() =>
        JsonDocument.Parse(File.ReadAllText(RepositoryPaths.Combine("backend", "services", "insight", "analytics-rules", "cases.json"))));

    #endregion

    #region Public methods

    /// <summary>The cases of one section, by name, as xUnit data.</summary>
    /// <param name="section"><c>members</c>, <c>rates</c> or <c>policy</c>.</param>
    /// <returns>Each case's name, or its index for rates.</returns>
    public static TheoryData<string> Names(string section)
    {
        var data = new TheoryData<string>();
        var index = 0;
        foreach (var item in Document.Value.RootElement.GetProperty(section).EnumerateArray())
        {
            data.Add(item.TryGetProperty("name", out var name) ? name.GetString()! : index.ToString(CultureInfo.InvariantCulture));
            index++;
        }

        return data;
    }

    /// <summary>One case of a section, by name (or index for rates).</summary>
    /// <param name="section"><c>members</c>, <c>rates</c> or <c>policy</c>.</param>
    /// <param name="name">The case's name or index.</param>
    /// <returns>The case.</returns>
    public static JsonElement Case(string section, string name)
    {
        var index = 0;
        foreach (var item in Document.Value.RootElement.GetProperty(section).EnumerateArray())
        {
            var key = item.TryGetProperty("name", out var n) ? n.GetString() : index.ToString(CultureInfo.InvariantCulture);
            if (key == name)
            {
                return item;
            }

            index++;
        }

        throw new KeyNotFoundException($"No {section} case '{name}'.");
    }

    /// <summary>Every case of a section.</summary>
    /// <param name="section"><c>members</c>, <c>rates</c> or <c>policy</c>.</param>
    /// <returns>The cases.</returns>
    public static IEnumerable<JsonElement> All(string section) => Document.Value.RootElement.GetProperty(section).EnumerateArray();

    /// <summary>A <c>YYYY-MM-DD</c> property.</summary>
    /// <param name="element">The object.</param>
    /// <param name="property">The property.</param>
    /// <returns>The date.</returns>
    public static DateOnly Date(JsonElement element, string property) =>
        DateOnly.ParseExact(element.GetProperty(property).GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    #endregion
}
