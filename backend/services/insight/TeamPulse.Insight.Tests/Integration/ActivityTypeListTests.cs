using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Insight.Application.Validation;

namespace TeamPulse.Insight.Tests.Integration;

/// <summary>The service's activity types equal the canonical list in <c>contracts/openapi/habit.yaml</c> and its copy in <c>insight.yaml</c> (task T016).</summary>
public sealed class ActivityTypeListTests
{
    #region Tests

    /// <summary><see cref="ActivityTypes.All"/> equals both lists, in the same order.</summary>
    [Fact]
    public async Task Insight_types_equal_the_canonical_list()
    {
        var habit = await OpenApiContractComparer.LoadContractAsync("habit", TestContext.Current.CancellationToken);
        var insight = await OpenApiContractComparer.LoadContractAsync("insight", TestContext.Current.CancellationToken);
        var canonical = habit.Components!.Schemas!["ActivityType"].Enum!.Select(v => v!.GetValue<string>()).ToList();
        var contractCopy = insight.Components!.Schemas!["ActivityType"].Enum!.Select(v => v!.GetValue<string>()).ToList();

        Assert.Equal(canonical, ActivityTypes.All);
        Assert.Equal(canonical, contractCopy);
    }

    #endregion
}
