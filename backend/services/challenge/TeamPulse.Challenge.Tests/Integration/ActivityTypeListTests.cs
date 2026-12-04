using System.Text.Json;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Challenges.Domain.Challenges;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// The service's activity types equal the canonical list in <c>contracts/openapi/habit.yaml</c>, and the
/// copies in <c>challenge.yaml</c> and <c>challenge-joined.schema.json</c> equal it too (research R10).
/// </summary>
public sealed class ActivityTypeListTests
{
    #region Tests

    /// <summary><see cref="ActivityType.All"/> equals every list, in the same order.</summary>
    [Fact]
    public async Task Challenge_types_equal_the_canonical_list()
    {
        var habit = await OpenApiContractComparer.LoadContractAsync("habit", TestContext.Current.CancellationToken);
        var challenge = await OpenApiContractComparer.LoadContractAsync("challenge", TestContext.Current.CancellationToken);
        var canonical = habit.Components!.Schemas!["ActivityType"].Enum!.Select(v => v!.GetValue<string>()).ToList();
        var contractCopy = challenge.Components!.Schemas!["ActivityType"].Enum!.Select(v => v!.GetValue<string>()).ToList();
        using var schema = JsonDocument.Parse(await File.ReadAllTextAsync(
            RepositoryPaths.Combine("contracts", "events", "challenge-joined.schema.json"), TestContext.Current.CancellationToken));
        var eventCopy = schema.RootElement.GetProperty("properties").GetProperty("activityType").GetProperty("enum")
            .EnumerateArray().Select(v => v.GetString()!).ToList();

        var service = ActivityType.All.Select(t => t.Value).ToList();
        Assert.Equal(canonical, service);
        Assert.Equal(canonical, contractCopy);
        Assert.Equal(canonical, eventCopy);
    }

    #endregion
}
