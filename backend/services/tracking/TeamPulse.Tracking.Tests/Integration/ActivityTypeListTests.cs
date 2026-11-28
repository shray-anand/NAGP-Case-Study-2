using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>Tracking's activity types equal the canonical list in <c>contracts/openapi/habit.yaml</c> (FR-002, data-model.md section 4).</summary>
public sealed class ActivityTypeListTests
{
    #region Tests

    /// <summary><see cref="ActivityType.All"/> equals the canonical enum, in the same order.</summary>
    [Fact]
    public async Task Tracking_types_equal_the_canonical_list()
    {
        var contract = await OpenApiContractComparer.LoadContractAsync("habit", TestContext.Current.CancellationToken);
        var canonical = contract.Components!.Schemas!["ActivityType"].Enum!.Select(v => v!.GetValue<string>()).ToList();

        Assert.Equal(canonical, ActivityType.All.Select(t => t.Value).ToList());
    }

    #endregion
}
