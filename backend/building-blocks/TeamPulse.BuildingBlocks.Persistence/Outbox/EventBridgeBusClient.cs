using Amazon;
using Amazon.EventBridge;
using Amazon.EventBridge.Model;
using Amazon.Runtime;
using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// The <see cref="IEventBusClient"/> over EventBridge's <c>PutEvents</c> (research R5). The same code
/// runs against the local dispatcher and EventBridge; only the client's endpoint and credentials
/// differ (D4, constitution Principle V). The AWS client is created at the first call, so invalid
/// settings fail through startup validation rather than while the host builds its services.
/// </summary>
public sealed class EventBridgeBusClient : IEventBusClient, IDisposable
{
    #region Constants and fields

    /// <summary>How long one call may take, so a hung bus can't hold the outbox row locks for long.</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);

    /// <summary>The AWS client, created at the first call.</summary>
    private readonly Lazy<IAmazonEventBridge> _eventBridge;

    #endregion

    #region Constructors

    /// <summary>Creates the client.</summary>
    /// <param name="options">The bus settings: the local endpoint, or the region.</param>
    public EventBridgeBusClient(IOptions<EventsOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _eventBridge = new Lazy<IAmazonEventBridge>(() => Create(options.Value), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<IReadOnlyList<BusEntryResult>> PutEventsAsync(IReadOnlyList<BusEntry> entries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CallTimeout);
        var request = new PutEventsRequest
        {
            Entries = entries.Select(e => new PutEventsRequestEntry
            {
                Source = e.Source,
                DetailType = e.DetailType,
                Detail = e.Detail,
                EventBusName = e.EventBusName,
                Time = e.Time.UtcDateTime,
            }).ToList(),
        };

        var response = await _eventBridge.Value.PutEventsAsync(request, timeout.Token);
        var results = response.Entries ?? [];
        return entries
            .Select((_, i) => i < results.Count && string.IsNullOrEmpty(results[i].ErrorCode)
                ? BusEntryResult.Accepted
                : new BusEntryResult(i < results.Count ? results[i].ErrorCode : "missing_result"))
            .ToList();
    }

    /// <summary>Disposes the AWS client, if it was created.</summary>
    public void Dispose()
    {
        if (_eventBridge.IsValueCreated)
        {
            _eventBridge.Value.Dispose();
        }
    }

    /// <summary>
    /// The EventBridge client: against <c>Events__ServiceUrl</c> with anonymous credentials when it is
    /// set (locally, research R5), otherwise against the region's EventBridge with the default
    /// credential chain (the ECS task role). The SDK doesn't retry: the outbox owns retries.
    /// </summary>
    /// <param name="options">The bus settings.</param>
    /// <returns>The configured client.</returns>
    public static IAmazonEventBridge Create(EventsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var config = new AmazonEventBridgeConfig
        {
            Timeout = CallTimeout,
            MaxErrorRetry = 0,
        };
        if (options.UsesLocalEndpoint)
        {
            config.ServiceURL = options.ServiceUrl;
            config.AuthenticationRegion = string.IsNullOrWhiteSpace(options.Region) ? "us-east-1" : options.Region;
            return new AmazonEventBridgeClient(new AnonymousAWSCredentials(), config);
        }

        config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        return new AmazonEventBridgeClient(config);
    }

    #endregion
}
