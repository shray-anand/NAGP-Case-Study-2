using System.Reflection;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Tracking.Application.Abstractions;
using TeamPulse.Tracking.Infrastructure.Streaks;

namespace TeamPulse.Tracking.Tests.Unit;

/// <summary>
/// FR-022: an error DynamoDB itself answers with (throttling, an internal error, access denied) makes
/// both streak reads fail as <see cref="StreakStoreUnavailableException"/>, so they answer <c>503</c>,
/// not an unhandled <c>500</c>. The classification itself is tested with the shared library
/// (<c>DynamoStoreFailureTests</c>); this checks Tracking's mapping onto its own exception.
/// </summary>
public sealed class DynamoStreakQueriesErrorTests
{
    #region Tests

    /// <summary>Each service error becomes kind <c>error</c> on both reads, with the cause kept.</summary>
    [Fact]
    public async Task A_service_error_is_store_unavailable()
    {
        Exception[] errors =
        [
            new ProvisionedThroughputExceededException("throttled"),
            new RequestLimitExceededException("throttled"),
            new InternalServerErrorException("internal"),
            new AmazonDynamoDBException("User is not authorized to perform: dynamodb:Query"),
        ];

        foreach (var error in errors)
        {
            var queries = Queries(error);
            var one = await Assert.ThrowsAsync<StreakStoreUnavailableException>(
                () => queries.GetAsync(Guid.NewGuid(), Guid.NewGuid(), TestContext.Current.CancellationToken));
            var list = await Assert.ThrowsAsync<StreakStoreUnavailableException>(
                () => queries.ListAsync(Guid.NewGuid(), TestContext.Current.CancellationToken));

            Assert.Equal(StreakStoreUnavailableException.Error, one.Kind);
            Assert.Equal(StreakStoreUnavailableException.Error, list.Kind);
            Assert.Same(error, one.InnerException);
        }
    }

    /// <summary>A missing table keeps its own kind, ahead of the general service-error catch.</summary>
    [Fact]
    public async Task A_missing_table_keeps_its_kind()
    {
        var queries = Queries(new ResourceNotFoundException("no table"));

        var error = await Assert.ThrowsAsync<StreakStoreUnavailableException>(
            () => queries.GetAsync(Guid.NewGuid(), Guid.NewGuid(), TestContext.Current.CancellationToken));

        Assert.Equal(StreakStoreUnavailableException.MissingTable, error.Kind);
    }

    #endregion

    #region Private methods

    /// <summary>Streak queries over a client whose reads all fail with <paramref name="error"/>.</summary>
    private static DynamoStreakQueries Queries(Exception error)
    {
        var dynamo = DispatchProxy.Create<IAmazonDynamoDB, ThrowingDynamo>();
        ((ThrowingDynamo)(object)dynamo).Error = error;
        return new DynamoStreakQueries(new DynamoStore<StreakStore>(dynamo, new DynamoStoreOptions { TableName = StreakStore.DefaultTableName }, StreakStore.SectionName));
    }

    #endregion

    #region Nested types

    /// <summary>An <see cref="IAmazonDynamoDB"/> whose <c>GetItemAsync</c> and <c>QueryAsync</c> fail with <see cref="Error"/>.</summary>
    public class ThrowingDynamo : DispatchProxy
    {
        /// <summary>The error every read fails with.</summary>
        public Exception Error { get; set; } = new InvalidOperationException("No error set.");

        /// <summary>Fails the two reads the queries use; anything else is not expected.</summary>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IAmazonDynamoDB.GetItemAsync) => Task.FromException<GetItemResponse>(Error),
            nameof(IAmazonDynamoDB.QueryAsync) => Task.FromException<QueryResponse>(Error),
            _ => throw new NotSupportedException(targetMethod?.Name),
        };
    }

    #endregion
}
