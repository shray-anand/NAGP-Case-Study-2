using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Options;

namespace TeamPulse.Tracking.Infrastructure.Streaks;

/// <summary>
/// Makes one throwaway read of the streak store in the background when the service starts
/// (specs/004-event-pipeline-streaks research R17). The SDK's first call resolves its endpoint,
/// signs and opens a connection, which in a small container can take longer than
/// <c>Streaks__TimeoutMs</c>, so without this the first member's streak read would answer <c>503</c>.
/// It never blocks startup or health, and any failure is ignored: the store may not exist yet.
/// </summary>
public sealed class StreakStoreWarmup : IHostedService, IDisposable
{
    #region Constants and fields

    /// <summary>A key no item has: the read only warms the client.</summary>
    private const string WarmupKey = "WARMUP";

    /// <summary>How long the warm-up read may take.</summary>
    private static readonly TimeSpan WarmupTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Resolves the client and the settings only when the read runs: resolving them while the host
    /// builds its hosted services would validate the settings there, and a failed validation would
    /// then break the host's own error handling instead of failing startup cleanly.
    /// </summary>
    private readonly IServiceProvider _services;

    /// <summary>Stops the read when the service stops first.</summary>
    private readonly CancellationTokenSource _stopping = new();

    #endregion

    #region Constructors

    /// <summary>Creates the warm-up.</summary>
    /// <param name="services">The service provider the client and the <c>Streaks__*</c> settings come from.</param>
    public StreakStoreWarmup(IServiceProvider services)
    {
        _services = services;
    }

    #endregion

    #region Public methods

    /// <summary>Starts the read in the background and returns at once.</summary>
    /// <param name="cancellationToken">Unused: startup never waits for the read.</param>
    /// <returns>A completed task.</returns>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = Task.Run(WarmAsync, CancellationToken.None);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Cancels a read still running. Safe to call more than once: a host can stop its hosted services
    /// twice (the test host does on shutdown), so the token source is disposed only in <see cref="Dispose"/>.
    /// </summary>
    /// <param name="cancellationToken">Unused.</param>
    /// <returns>A task that completes once the cancellation is signalled.</returns>
    public Task StopAsync(CancellationToken cancellationToken) => _stopping.CancelAsync();

    /// <summary>Releases the token source when the container disposes the service, after the host has stopped.</summary>
    public void Dispose() => _stopping.Dispose();

    #endregion

    #region Private methods

    /// <summary>Reads a key that never exists, ignoring every outcome.</summary>
    private async Task WarmAsync()
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
            timeout.CancelAfter(WarmupTimeout);
            var dynamo = _services.GetRequiredService<IAmazonDynamoDB>();
            var options = _services.GetRequiredService<IOptions<StreaksOptions>>().Value;
            await dynamo.GetItemAsync(
                new GetItemRequest
                {
                    TableName = options.TableName,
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
