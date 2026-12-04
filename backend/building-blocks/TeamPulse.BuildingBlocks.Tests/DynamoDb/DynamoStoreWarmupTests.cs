using Microsoft.Extensions.DependencyInjection;
using TeamPulse.BuildingBlocks.DynamoDb;

namespace TeamPulse.BuildingBlocks.Tests.DynamoDb;

/// <summary>
/// The store warm-up (specs/004-event-pipeline-streaks research R17) reads once in the background,
/// ignores a failed read, and survives every shutdown order a host uses: stopping before it started (a
/// failed start), stopping twice, and stopping after the container disposed it.
/// </summary>
public sealed class DynamoStoreWarmupTests
{
    #region Tests

    /// <summary>Stopping a warm-up that never started, twice, then after disposal, throws nothing.</summary>
    [Fact]
    public async Task Stopping_without_a_start_twice_and_after_disposal_throws_nothing()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var warmup = new DynamoStoreWarmup<DynamoStoreWarmupTests>(services);

        await warmup.StopAsync(TestContext.Current.CancellationToken);
        await warmup.StopAsync(TestContext.Current.CancellationToken);
        warmup.Dispose();
        await warmup.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>A warm-up whose read fails (here, no store is registered) stops cleanly, also after disposal.</summary>
    [Fact]
    public async Task A_failed_read_is_ignored_and_stopping_after_disposal_throws_nothing()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var warmup = new DynamoStoreWarmup<DynamoStoreWarmupTests>(services);

        await warmup.StartAsync(TestContext.Current.CancellationToken);
        await warmup.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await warmup.StopAsync(TestContext.Current.CancellationToken);
        warmup.Dispose();
        await warmup.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>An unreachable store is ignored too, and the read runs in the background, not at start.</summary>
    [Fact]
    public async Task An_unreachable_store_is_ignored()
    {
        var services = new ServiceCollection();
        services.AddSingleton(DynamoStore<DynamoStoreWarmupTests>.Create(
            new DynamoStoreOptions { TableName = "t", ServiceUrl = "http://127.0.0.1:9", TimeoutMs = 200 }, "Progress"));
        await using var provider = services.BuildServiceProvider();
        var warmup = new DynamoStoreWarmup<DynamoStoreWarmupTests>(provider);

        await warmup.StartAsync(TestContext.Current.CancellationToken);
        await warmup.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await warmup.StopAsync(TestContext.Current.CancellationToken);

        Assert.True(warmup.ExecuteTask.IsCompletedSuccessfully);
    }

    #endregion
}
