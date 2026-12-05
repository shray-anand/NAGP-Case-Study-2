using Amazon.DynamoDBv2;

namespace TeamPulse.BuildingBlocks.DynamoDb;

/// <summary>
/// One registered store: its settings, its client, and reads and writes that apply the store's
/// timeout and classify failures (D24, research R13; writes since specs/007-notifications-reminders
/// research R13). <typeparamref name="TMarker"/> tells stores apart, so a service can register
/// several (one per configuration section).
/// </summary>
/// <typeparam name="TMarker">The type that names this store, usually a marker class in the service's infrastructure.</typeparam>
public sealed class DynamoStore<TMarker> : IDisposable
    where TMarker : class
{
    #region Constants and fields

    /// <summary>Whether this instance created the client and so disposes it.</summary>
    private readonly bool _ownsClient;

    #endregion

    #region Constructors

    /// <summary>Creates the store over an existing client, which the caller keeps owning.</summary>
    /// <param name="client">The DynamoDB client.</param>
    /// <param name="options">The store's settings.</param>
    /// <param name="sectionName">The configuration section the settings came from.</param>
    public DynamoStore(IAmazonDynamoDB client, DynamoStoreOptions options, string sectionName)
        : this(client, options, sectionName, ownsClient: false)
    {
    }

    /// <summary>Creates the store.</summary>
    private DynamoStore(IAmazonDynamoDB client, DynamoStoreOptions options, string sectionName, bool ownsClient)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrEmpty(sectionName);
        Client = client;
        Options = options;
        SectionName = sectionName;
        _ownsClient = ownsClient;
    }

    #endregion

    #region Properties

    /// <summary>The DynamoDB client.</summary>
    public IAmazonDynamoDB Client { get; }

    /// <summary>The store's settings.</summary>
    public DynamoStoreOptions Options { get; }

    /// <summary>The configuration section, for example <c>Progress</c>.</summary>
    public string SectionName { get; }

    /// <summary>The table every read and write targets.</summary>
    public string TableName => Options.TableName;

    #endregion

    #region Public methods

    /// <summary>Creates the store and its own client from validated settings.</summary>
    /// <param name="options">The store's settings.</param>
    /// <param name="sectionName">The configuration section the settings came from.</param>
    /// <returns>The store, which disposes its client.</returns>
    public static DynamoStore<TMarker> Create(DynamoStoreOptions options, string sectionName) =>
        new(DynamoStoreClient.Create(options), options, sectionName, ownsClient: true);

    /// <summary>
    /// Runs one read within the store's timeout. A store failure becomes
    /// <see cref="DynamoStoreUnavailableException"/> with its kind; a cancellation the caller asked
    /// for and errors that aren't the store's pass through unchanged.
    /// </summary>
    /// <typeparam name="T">The read's result.</typeparam>
    /// <param name="read">The read, given the client and a token that fires at the timeout.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The read's result.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be read in time.</exception>
    public Task<T> ReadAsync<T>(Func<IAmazonDynamoDB, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        return RunAsync(read, cancellationToken);
    }

    /// <summary>
    /// Runs one single-item write (<c>PutItem</c>, <c>UpdateItem</c>, <c>DeleteItem</c>) within the
    /// store's timeout, with the same classification as <see cref="ReadAsync{T}"/>. A failed
    /// condition (<c>ConditionalCheckFailedException</c>) and a cancelled transaction
    /// (<c>TransactionCanceledException</c>) are answers, not outages, so they reach the caller
    /// unchanged (specs/007-notifications-reminders research R13).
    /// </summary>
    /// <typeparam name="T">The write's result.</typeparam>
    /// <param name="write">The write, given the client and a token that fires at the timeout.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>The write's result.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store couldn't be written in time.</exception>
    public Task<T> WriteAsync<T>(Func<IAmazonDynamoDB, CancellationToken, Task<T>> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        return RunAsync(write, cancellationToken);
    }

    /// <summary>Disposes the client when this store created it.</summary>
    public void Dispose()
    {
        if (_ownsClient)
        {
            Client.Dispose();
        }
    }

    #endregion

    #region Private methods

    /// <summary>Runs one call within the store's timeout and turns a store failure into <see cref="DynamoStoreUnavailableException"/>.</summary>
    private async Task<T> RunAsync<T>(Func<IAmazonDynamoDB, CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Options.Timeout);
        try
        {
            return await call(Client, timeout.Token);
        }
        catch (Exception ex) when (DynamoStoreFailure.Classify(ex, cancellationToken) is { } kind)
        {
            throw new DynamoStoreUnavailableException(kind, ex);
        }
    }

    #endregion
}
