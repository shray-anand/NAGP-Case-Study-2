using System.Net.Sockets;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;

namespace TeamPulse.BuildingBlocks.DynamoDb;

/// <summary>
/// Classifies what went wrong with a store read or write into the kinds services log and answer
/// <c>503</c> for (<c>streak_read_failed.kind</c>, <c>progress_read_failed.kind</c>; research R13): a
/// timeout, an unreachable store, a missing table, or any other store error. A failed write
/// condition and a cancelled transaction are answers the caller acts on, not store failures
/// (specs/007-notifications-reminders research R13).
/// </summary>
public static class DynamoStoreFailure
{
    #region Constants and fields

    /// <summary>The read took longer than the store's timeout.</summary>
    public const string Timeout = "timeout";

    /// <summary>The store couldn't be reached.</summary>
    public const string Unreachable = "unreachable";

    /// <summary>The table doesn't exist (yet).</summary>
    public const string MissingTable = "missing_table";

    /// <summary>Any other store error: throttling, an internal error, access denied.</summary>
    public const string Error = "error";

    #endregion

    #region Public methods

    /// <summary>
    /// The kind of <paramref name="exception"/>, or null when it isn't a store failure: a cancellation
    /// the caller asked for, a failed condition or cancelled transaction, or an error that isn't the
    /// store's.
    /// </summary>
    /// <param name="exception">What the read threw.</param>
    /// <param name="callerToken">The caller's token, to tell a timeout from a cancellation the caller asked for.</param>
    /// <returns>One of the kind constants, or null.</returns>
    public static string? Classify(Exception exception, CancellationToken callerToken)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception switch
        {
            OperationCanceledException when callerToken.IsCancellationRequested => null,
            ConditionalCheckFailedException or TransactionCanceledException => null,
            OperationCanceledException => Timeout,

            // The SDK's own timeout (AmazonDynamoDBConfig.Timeout, set to the same value as the
            // store's) throws TimeoutException, not a cancellation, when it fires first.
            TimeoutException => Timeout,
            ResourceNotFoundException => MissingTable,
            HttpRequestException or SocketException => Unreachable,
            AmazonServiceException { InnerException: HttpRequestException or SocketException } => Unreachable,

            // An error DynamoDB answered with. AmazonServiceException doesn't derive from
            // AmazonClientException, so both are listed.
            AmazonServiceException or AmazonClientException => Error,
            _ => null,
        };
    }

    #endregion
}
