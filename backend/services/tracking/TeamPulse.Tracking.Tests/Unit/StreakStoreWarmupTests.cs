using Microsoft.Extensions.DependencyInjection;
using TeamPulse.Tracking.Infrastructure.Streaks;

namespace TeamPulse.Tracking.Tests.Unit;

/// <summary>
/// The streak store warm-up (research R17) survives the host's shutdown order: a host can stop its
/// hosted services twice, and the container disposes them afterwards.
/// </summary>
public sealed class StreakStoreWarmupTests
{
    #region Tests

    /// <summary>Stopping twice, then disposing, throws nothing.</summary>
    [Fact]
    public async Task Stopping_twice_then_disposing_throws_nothing()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var warmup = new StreakStoreWarmup(services);

        await warmup.StopAsync(TestContext.Current.CancellationToken);
        await warmup.StopAsync(TestContext.Current.CancellationToken);
        warmup.Dispose();
    }

    #endregion
}
