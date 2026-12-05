using System.Net.Sockets;
using System.Reflection;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using TeamPulse.BuildingBlocks.DynamoDb;

namespace TeamPulse.BuildingBlocks.Tests.DynamoDb;

/// <summary>
/// Store failures are classified into the kinds services log as <c>progress_read_failed.kind</c> and
/// <c>streak_read_failed.kind</c> (specs/005-challenges-leaderboards-badges data-model.md section 16):
/// a timeout, an unreachable host, a missing table, and any other SDK error. A cancellation the caller
/// asked for is not a store failure.
/// </summary>
public sealed class DynamoStoreFailureTests
{
    #region Tests

    /// <summary>Each exception maps to its kind.</summary>
    [Fact]
    public void Each_failure_maps_to_its_kind()
    {
        var none = CancellationToken.None;

        Assert.Equal(DynamoStoreFailure.Timeout, DynamoStoreFailure.Classify(new TaskCanceledException(), none));
        Assert.Equal(DynamoStoreFailure.Unreachable, DynamoStoreFailure.Classify(new HttpRequestException("refused"), none));
        Assert.Equal(DynamoStoreFailure.Unreachable, DynamoStoreFailure.Classify(new SocketException(), none));
        Assert.Equal(
            DynamoStoreFailure.Unreachable,
            DynamoStoreFailure.Classify(new AmazonServiceException("wrapped", new HttpRequestException("refused")), none));
        Assert.Equal(DynamoStoreFailure.MissingTable, DynamoStoreFailure.Classify(new ResourceNotFoundException("no table"), none));
    }

    /// <summary>
    /// The SDK's own timeout (<c>AmazonDynamoDBConfig.Timeout</c>) surfaces as a
    /// <see cref="TimeoutException"/> wrapping the cancelled HTTP call, not as a cancellation: it is
    /// kind <c>timeout</c> too, whichever of the two timeouts fires first.
    /// </summary>
    [Fact]
    public void The_sdks_own_timeout_is_a_timeout()
    {
        var sdkTimeout = new TimeoutException("The operation was canceled.", new TaskCanceledException());

        Assert.Equal(DynamoStoreFailure.Timeout, DynamoStoreFailure.Classify(sdkTimeout, CancellationToken.None));
    }

    /// <summary>Throttling, internal errors, access denied and client errors are kind <c>error</c>.</summary>
    [Fact]
    public void Other_sdk_errors_are_kind_error()
    {
        Exception[] errors =
        [
            new ProvisionedThroughputExceededException("throttled"),
            new RequestLimitExceededException("throttled"),
            new InternalServerErrorException("internal"),
            new AmazonDynamoDBException("User is not authorized to perform: dynamodb:Query"),
            new AmazonClientException("client"),
        ];

        Assert.All(errors, e => Assert.Equal(DynamoStoreFailure.Error, DynamoStoreFailure.Classify(e, CancellationToken.None)));
    }

    /// <summary>A cancellation the caller asked for, and an error that isn't the store's, are not classified.</summary>
    [Fact]
    public void Caller_cancellation_and_unrelated_errors_are_not_store_failures()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.Null(DynamoStoreFailure.Classify(new OperationCanceledException(), cancelled.Token));
        Assert.Null(DynamoStoreFailure.Classify(new InvalidOperationException("bug"), CancellationToken.None));
    }

    /// <summary><see cref="DynamoStore{TMarker}.ReadAsync"/> wraps a store failure with its kind and keeps the cause.</summary>
    [Fact]
    public async Task ReadAsync_wraps_store_failures()
    {
        var cause = new ProvisionedThroughputExceededException("throttled");
        using var store = new DynamoStore<DynamoStoreFailureTests>(Throwing(cause), Options(), "Progress");

        var error = await Assert.ThrowsAsync<DynamoStoreUnavailableException>(
            () => store.ReadAsync((client, ct) => client.GetItemAsync(new GetItemRequest(), ct), TestContext.Current.CancellationToken));

        Assert.Equal(DynamoStoreFailure.Error, error.Kind);
        Assert.Same(cause, error.InnerException);
    }

    /// <summary>A read slower than the store's timeout fails as <c>timeout</c>, close to the timeout.</summary>
    [Fact]
    public async Task ReadAsync_applies_the_timeout()
    {
        var options = Options();
        options.TimeoutMs = 200;
        using var store = new DynamoStore<DynamoStoreFailureTests>(Throwing(new InvalidOperationException("unused")), options, "Progress");

        var started = DateTime.UtcNow;
        var error = await Assert.ThrowsAsync<DynamoStoreUnavailableException>(
            () => store.ReadAsync<int>(async (_, ct) => { await Task.Delay(TimeSpan.FromSeconds(10), ct); return 0; }, TestContext.Current.CancellationToken));

        Assert.Equal(DynamoStoreFailure.Timeout, error.Kind);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
    }

    #endregion

    #region Private methods

    /// <summary>Local settings with the default timeout.</summary>
    private static DynamoStoreOptions Options() => new() { TableName = "t", ServiceUrl = "http://127.0.0.1:9" };

    /// <summary>A client whose every call fails with <paramref name="error"/>.</summary>
    private static IAmazonDynamoDB Throwing(Exception error)
    {
        var dynamo = DispatchProxy.Create<IAmazonDynamoDB, ThrowingDynamo>();
        ((ThrowingDynamo)(object)dynamo).Error = error;
        return dynamo;
    }

    #endregion

    #region Nested types

    /// <summary>An <see cref="IAmazonDynamoDB"/> whose <c>GetItemAsync</c> and <c>QueryAsync</c> fail with <see cref="Error"/>.</summary>
    public class ThrowingDynamo : DispatchProxy
    {
        /// <summary>The error every read fails with.</summary>
        public Exception Error { get; set; } = new InvalidOperationException("No error set.");

        /// <summary>Fails the reads; disposal does nothing; anything else is not expected.</summary>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IAmazonDynamoDB.GetItemAsync) => Task.FromException<GetItemResponse>(Error),
            nameof(IAmazonDynamoDB.QueryAsync) => Task.FromException<QueryResponse>(Error),
            nameof(IDisposable.Dispose) => null,
            _ => throw new NotSupportedException(targetMethod?.Name),
        };
    }

    #endregion
}
