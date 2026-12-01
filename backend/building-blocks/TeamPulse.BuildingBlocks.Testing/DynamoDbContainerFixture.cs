using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Testcontainers.DynamoDb;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// One throwaway DynamoDB Local container for a whole test assembly (specs/004-event-pipeline-streaks
/// research R14), the same image Compose uses. Register it with
/// <c>[assembly: AssemblyFixture(typeof(DynamoDbContainerFixture))]</c>. Each test class creates its own
/// table with <see cref="CreateTableAsync"/>, so classes run in parallel without sharing data.
/// </summary>
public sealed class DynamoDbContainerFixture : IAsyncLifetime
{
    #region Constants and fields

    /// <summary>The DynamoDB Local image, kept equal to the one in <c>compose.yaml</c>.</summary>
    public const string Image = "amazon/dynamodb-local:3.3.2";

    /// <summary>The placeholder key DynamoDB Local accepts; it opens nothing.</summary>
    public const string PlaceholderKey = "local";

    /// <summary>The container, started by <see cref="InitializeAsync"/>.</summary>
    private readonly DynamoDbContainer _container = new DynamoDbBuilder(Image).Build();

    /// <summary>A client for seeding and checks, created once the container runs.</summary>
    private AmazonDynamoDBClient? _client;

    #endregion

    #region Properties

    /// <summary>The endpoint a service's <c>ServiceURL</c> points at, for example <c>http://127.0.0.1:49153</c>.</summary>
    public string ServiceUrl => _container.GetConnectionString();

    /// <summary>A client for seeding and checks.</summary>
    public IAmazonDynamoDB Client => _client ?? throw new InvalidOperationException("The container isn't started yet.");

    #endregion

    #region Public methods

    /// <summary>Starts the container once, before the assembly's first test.</summary>
    /// <returns>A task that completes when the container accepts requests.</returns>
    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _client = new AmazonDynamoDBClient(
            new BasicAWSCredentials(PlaceholderKey, PlaceholderKey),
            new AmazonDynamoDBConfig { ServiceURL = ServiceUrl, AuthenticationRegion = "us-east-1" });
    }

    /// <summary>
    /// Creates an empty table, <c>&lt;prefix&gt;-&lt;guid&gt;</c>, with string keys <c>pk</c> (partition) and
    /// <c>sk</c> (sort), the key schema of every TeamPulse DynamoDB table, and returns its name.
    /// </summary>
    /// <param name="prefix">A table name prefix, for example <c>tracking-streaks</c>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The new table's name.</returns>
    public async Task<string> CreateTableAsync(string prefix, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        var name = $"{prefix}-{Guid.NewGuid():N}";
        await Client.CreateTableAsync(
            new CreateTableRequest
            {
                TableName = name,
                AttributeDefinitions =
                [
                    new AttributeDefinition("pk", ScalarAttributeType.S),
                    new AttributeDefinition("sk", ScalarAttributeType.S),
                ],
                KeySchema = [new KeySchemaElement("pk", KeyType.HASH), new KeySchemaElement("sk", KeyType.RANGE)],
                BillingMode = BillingMode.PAY_PER_REQUEST,
            },
            cancellationToken);
        return name;
    }

    /// <summary>Writes <paramref name="items"/> to <paramref name="table"/>, as a consumer would have.</summary>
    /// <param name="table">The table.</param>
    /// <param name="items">The items, in DynamoDB's attribute format.</param>
    /// <param name="cancellationToken">Cancels the requests.</param>
    /// <returns>A task that completes when every item is written.</returns>
    public async Task PutItemsAsync(string table, IEnumerable<Dictionary<string, AttributeValue>> items, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        foreach (var item in items)
        {
            await Client.PutItemAsync(new PutItemRequest { TableName = table, Item = item }, cancellationToken);
        }
    }

    /// <summary>Deletes a table, for tests that need the store to be missing.</summary>
    /// <param name="table">The table.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes when the table is gone.</returns>
    public async Task DeleteTableAsync(string table, CancellationToken cancellationToken = default) =>
        await Client.DeleteTableAsync(new DeleteTableRequest { TableName = table }, cancellationToken);

    /// <summary>Removes the container after the assembly's last test.</summary>
    /// <returns>A task that completes when the container is gone.</returns>
    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        await _container.DisposeAsync();
    }

    #endregion
}
