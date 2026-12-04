using System.Reflection;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;

namespace TeamPulse.BuildingBlocks.Tests.DynamoDb;

/// <summary>
/// <see cref="DynamoStore{TMarker}.WriteAsync"/> (specs/007-notifications-reminders research R13):
/// the store's timeout and failure kinds apply to writes as to reads, while a failed condition and a
/// cancelled transaction reach the caller unchanged, because they are answers, not outages.
/// </summary>
public sealed class DynamoStoreWriteTests
{
    #region Tests

    /// <summary>A write slower than the store's timeout fails as <c>timeout</c>, close to the timeout.</summary>
    [Fact]
    public async Task A_slow_write_becomes_a_timeout()
    {
        var options = Options();
        options.TimeoutMs = 200;
        using var store = new DynamoStore<DynamoStoreWriteTests>(Failing(new InvalidOperationException("unused")), options, "Reminders");

        var started = DateTime.UtcNow;
        var error = await Assert.ThrowsAsync<DynamoStoreUnavailableException>(
            () => store.WriteAsync<int>(async (_, ct) => { await Task.Delay(TimeSpan.FromSeconds(10), ct); return 0; }, TestContext.Current.CancellationToken));

        Assert.Equal(DynamoStoreFailure.Timeout, error.Kind);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
    }

    /// <summary>A write to a host that doesn't resolve fails as <c>unreachable</c>.</summary>
    [Fact]
    public async Task An_unreachable_endpoint_becomes_unreachable()
    {
        // A .invalid name fails at once; a closed local port can take seconds to refuse on Windows.
        var options = Options();
        options.ServiceUrl = "http://dynamodb.invalid:8000";
        options.TimeoutMs = 10000;
        using var store = DynamoStore<DynamoStoreWriteTests>.Create(options, "Reminders");

        var error = await Assert.ThrowsAsync<DynamoStoreUnavailableException>(
            () => store.WriteAsync((client, ct) => client.PutItemAsync(PutRequest(), ct), TestContext.Current.CancellationToken));

        Assert.Equal(DynamoStoreFailure.Unreachable, error.Kind);
    }

    /// <summary>Another store error during a write is wrapped with its kind and keeps its cause.</summary>
    [Fact]
    public async Task A_store_error_is_wrapped_with_its_kind()
    {
        var cause = new ProvisionedThroughputExceededException("throttled");
        using var store = new DynamoStore<DynamoStoreWriteTests>(Failing(cause), Options(), "Reminders");

        var error = await Assert.ThrowsAsync<DynamoStoreUnavailableException>(
            () => store.WriteAsync((client, ct) => client.UpdateItemAsync(new UpdateItemRequest(), ct), TestContext.Current.CancellationToken));

        Assert.Equal(DynamoStoreFailure.Error, error.Kind);
        Assert.Same(cause, error.InnerException);
    }

    /// <summary>A failed condition reaches the caller unchanged, so it can read the old item and decide.</summary>
    [Fact]
    public async Task A_failed_condition_reaches_the_caller_unchanged()
    {
        var cause = new ConditionalCheckFailedException("The conditional request failed");
        using var store = new DynamoStore<DynamoStoreWriteTests>(Failing(cause), Options(), "Reminders");

        var error = await Assert.ThrowsAsync<ConditionalCheckFailedException>(
            () => store.WriteAsync((client, ct) => client.UpdateItemAsync(new UpdateItemRequest(), ct), TestContext.Current.CancellationToken));

        Assert.Same(cause, error);
    }

    /// <summary>A cancelled transaction reaches the caller unchanged too.</summary>
    [Fact]
    public async Task A_cancelled_transaction_reaches_the_caller_unchanged()
    {
        var cause = new TransactionCanceledException("Transaction cancelled");
        using var store = new DynamoStore<DynamoStoreWriteTests>(Failing(cause), Options(), "Reminders");

        var error = await Assert.ThrowsAsync<TransactionCanceledException>(
            () => store.WriteAsync((client, ct) => client.TransactWriteItemsAsync(new TransactWriteItemsRequest(), ct), TestContext.Current.CancellationToken));

        Assert.Same(cause, error);
    }

    /// <summary>Neither a failed condition nor a cancelled transaction is a store failure to classify.</summary>
    [Fact]
    public void Conditional_failures_are_not_classified()
    {
        Assert.Null(DynamoStoreFailure.Classify(new ConditionalCheckFailedException("failed"), CancellationToken.None));
        Assert.Null(DynamoStoreFailure.Classify(new TransactionCanceledException("cancelled"), CancellationToken.None));
    }

    /// <summary>Reads behave as before: a store error during a read is still wrapped.</summary>
    [Fact]
    public async Task Reads_are_unchanged()
    {
        var cause = new InternalServerErrorException("internal");
        using var store = new DynamoStore<DynamoStoreWriteTests>(Failing(cause), Options(), "Reminders");

        var error = await Assert.ThrowsAsync<DynamoStoreUnavailableException>(
            () => store.ReadAsync((client, ct) => client.GetItemAsync(new GetItemRequest(), ct), TestContext.Current.CancellationToken));

        Assert.Equal(DynamoStoreFailure.Error, error.Kind);
    }

    #endregion

    #region Private methods

    /// <summary>Local settings pointing at a port nothing listens on.</summary>
    private static DynamoStoreOptions Options() => new() { TableName = "t", ServiceUrl = "http://127.0.0.1:9" };

    /// <summary>A put of one small item.</summary>
    private static PutItemRequest PutRequest() => new()
    {
        TableName = "t",
        Item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p" }, ["sk"] = new() { S = "s" } },
    };

    /// <summary>A client whose every call fails with <paramref name="error"/>.</summary>
    private static IAmazonDynamoDB Failing(Exception error)
    {
        var dynamo = DispatchProxy.Create<IAmazonDynamoDB, FailingDynamo>();
        ((FailingDynamo)(object)dynamo).Error = error;
        return dynamo;
    }

    #endregion

    #region Nested types

    /// <summary>An <see cref="IAmazonDynamoDB"/> whose reads and writes fail with <see cref="Error"/>.</summary>
    public class FailingDynamo : DispatchProxy
    {
        /// <summary>The error every call fails with.</summary>
        public Exception Error { get; set; } = new InvalidOperationException("No error set.");

        /// <summary>Fails the reads and writes; disposal does nothing; anything else is not expected.</summary>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IAmazonDynamoDB.GetItemAsync) => Task.FromException<GetItemResponse>(Error),
            nameof(IAmazonDynamoDB.QueryAsync) => Task.FromException<QueryResponse>(Error),
            nameof(IAmazonDynamoDB.PutItemAsync) => Task.FromException<PutItemResponse>(Error),
            nameof(IAmazonDynamoDB.UpdateItemAsync) => Task.FromException<UpdateItemResponse>(Error),
            nameof(IAmazonDynamoDB.DeleteItemAsync) => Task.FromException<DeleteItemResponse>(Error),
            nameof(IAmazonDynamoDB.TransactWriteItemsAsync) => Task.FromException<TransactWriteItemsResponse>(Error),
            nameof(IDisposable.Dispose) => null,
            _ => throw new NotSupportedException(targetMethod?.Name),
        };
    }

    #endregion
}
