using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace TeamPulse.BuildingBlocks.DynamoDb;

/// <summary>
/// Makes one throwaway read of a store in the background when the service starts
/// (specs/004-event-pipeline-streaks research R17). The SDK's first call resolves its endpoint, signs
/// and opens a connection, which in a small container can take longer than the store's timeout, so
/// without this the first member's read would answer <c>503</c>. It never blocks startup or health,
/// and any failure is ignored: the table may not exist yet. A <see cref="BackgroundService"/> owns the
/// stopping token, so stopping before start, stopping twice and stopping after disposal (all seen in
/// test hosts, for example after a failed start) are safe.
/// </summary>
/// <typeparam name="TMarker">The store to warm up.</typeparam>
public sealed class DynamoStoreWarmup<TMarker> : BackgroundService
    where TMarker : class
{
    #region Constants and fields

    /// <summary>A key no item has: the read only warms the client.</summary>
    private const string WarmupKey = "WARMUP";

    /// <summary>How long the warm-up read may take.</summary>
    private static readonly TimeSpan WarmupTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Resolves the store only when the read runs: resolving it while the host builds its hosted
    /// services would validate the settings there, and a failed validation would then break the
    /// host's own error handling instead of failing startup cleanly.
    /// </summary>
    private readonly IServiceProvider _services;

    #endregion

    #region Constructors

    /// <summary>Creates the warm-up.</summary>
    /// <param name="services">The service provider the store comes from.</param>
    public DynamoStoreWarmup(IServiceProvider services)
    {
        _services = services;
    }

    #endregion

    #region Protected methods

    /// <summary>Reads a key that never exists, ignoring every outcome. Runs in the background from .NET 10 on.</summary>
    /// <param name="stoppingToken">Cancels the read when the service stops first.</param>
    /// <returns>A task that completes when the read has finished, failed or been cancelled.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(WarmupTimeout);
            var store = _services.GetRequiredService<DynamoStore<TMarker>>();
            await store.Client.GetItemAsync(
                new GetItemRequest
                {
                    TableName = store.TableName,
                    Key = new Dictionary<string, AttributeValue>
                    {
                        ["pk"] = new() { S = WarmupKey },
                        ["sk"] = new() { S = WarmupKey },
                    },
                },
                timeout.Token);
        }
#pragma warning disable CA1031 // A failed warm-up only means the first real read pays the cost.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    #endregion
}
