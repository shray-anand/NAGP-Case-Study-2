using Microsoft.Extensions.DependencyInjection;
using TeamPulse.Tracking.Infrastructure.Streaks;

namespace TeamPulse.Tracking.Tests.Unit;

/// <summary>
/// The streak store warm-up (research R17) survives every shutdown order a host uses: stopping before
/// it started (a failed start), stopping twice, and stopping after the container disposed it.
/// </summary>
public sealed class StreakStoreWarmupTests
{
    #region Tests

    /// <summary>Stopping a warm-up that never started, twice, then after disposal, throws nothing.</summary>
    [Fact]
    public async Task Stopping_without_a_start_twice_and_after_disposal_throws_nothing()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var warmup = new StreakStoreWarmup(services);

        await warmup.StopAsync(TestContext.Current.CancellationToken);
        await warmup.StopAsync(TestContext.Current.CancellationToken);
        warmup.Dispose();
        await warmup.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>A warm-up whose read fails (here, no client is registered) stops cleanly, also after disposal.</summary>
    [Fact]
    public async Task A_failed_read_is_ignored_and_stopping_after_disposal_throws_nothing()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var warmup = new StreakStoreWarmup(services);

        await warmup.StartAsync(TestContext.Current.CancellationToken);
        await warmup.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await warmup.StopAsync(TestContext.Current.CancellationToken);
        warmup.Dispose();
        await warmup.StopAsync(TestContext.Current.CancellationToken);
    }

    #endregion
}
