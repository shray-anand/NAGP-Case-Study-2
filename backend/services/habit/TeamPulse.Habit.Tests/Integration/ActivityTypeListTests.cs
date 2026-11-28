using System.Text.Json.Nodes;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Tests.Integration;

/// <summary>
/// One canonical activity type list (FR-002, data-model.md section 4): the enum in
/// <c>contracts/openapi/habit.yaml</c>. Every copy must equal it, in the same order.
/// </summary>
public sealed class ActivityTypeListTests
{
    #region Tests

    /// <summary>The copies in tracking.yaml, the four event schemas and Habit's <see cref="ActivityType.All"/> equal the canonical list.</summary>
    [Fact]
    public async Task Every_copy_equals_the_canonical_list()
    {
        var canonical = await EnumAsync("habit");

        Assert.Equal(["exercise", "hydration", "sleep", "mindfulness", "nutrition"], canonical);
        Assert.Equal(canonical, await EnumAsync("tracking"));
        foreach (var file in new[] { "habit-created", "habit-archived", "habit-completed", "activity-logged" })
        {
            var schema = JsonNode.Parse(File.ReadAllText(RepositoryPaths.Combine("contracts", "events", $"{file}.schema.json")))!;
            var values = schema["properties"]!["activityType"]!["enum"]!.AsArray().Select(v => v!.GetValue<string>()).ToList();
            Assert.Equal(canonical, values);
        }

        Assert.Equal(canonical, ActivityType.All.Select(t => t.Value).ToList());
    }

    #endregion

    #region Private methods

    /// <summary>The <c>ActivityType</c> enum of <c>contracts/openapi/&lt;service&gt;.yaml</c>, in order.</summary>
    private static async Task<List<string>> EnumAsync(string service)
    {
        var contract = await OpenApiContractComparer.LoadContractAsync(service, TestContext.Current.CancellationToken);
        return contract.Components!.Schemas!["ActivityType"].Enum!.Select(v => v!.GetValue<string>()).ToList();
    }

    #endregion
}
