using Amazon;
using Amazon.Runtime;
using Amazon.SQS;

namespace TeamPulse.Notification.Messaging;

/// <summary>
/// Creates the SQS client from <see cref="QueueOptions"/>: ElasticMQ with placeholder keys when
/// <c>Queue__ServiceUrl</c> is set, otherwise the region and the default credential chain (the task
/// role), as <c>DynamoStoreClient</c> does for DynamoDB.
/// </summary>
public static class QueueClientFactory
{
    #region Constants and fields

    /// <summary>The access key and secret used against a local endpoint.</summary>
    public const string PlaceholderKey = "local";

    /// <summary>The signing region against a local endpoint when no region is set.</summary>
    public const string LocalRegion = "us-east-1";

    #endregion

    #region Public methods

    /// <summary>Creates the client.</summary>
    /// <param name="options">The validated settings.</param>
    /// <returns>The SQS client.</returns>
    public static IAmazonSQS Create(QueueOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var config = new AmazonSQSConfig { MaxErrorRetry = 2 };
        if (options.UsesLocalEndpoint)
        {
            config.ServiceURL = options.ServiceUrl;
            config.AuthenticationRegion = string.IsNullOrWhiteSpace(options.Region) ? LocalRegion : options.Region;
            return new AmazonSQSClient(new BasicAWSCredentials(PlaceholderKey, PlaceholderKey), config);
        }

        config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        return new AmazonSQSClient(config);
    }

    #endregion
}
