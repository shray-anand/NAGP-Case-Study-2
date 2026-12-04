using Amazon;
using Amazon.DynamoDBv2;
using Amazon.Runtime;

namespace TeamPulse.BuildingBlocks.DynamoDb;

/// <summary>
/// Builds the DynamoDB client for a store (specs/004-event-pipeline-streaks research R9, D24). Locally
/// <see cref="DynamoStoreOptions.ServiceUrl"/> points at DynamoDB Local, which needs signed requests
/// but ignores the key, so fixed placeholder credentials are used. In AWS the region's endpoint and
/// the default credential chain (the ECS task role) apply. The code never branches on "local" beyond this.
/// </summary>
public static class DynamoStoreClient
{
    #region Constants and fields

    /// <summary>The placeholder key for DynamoDB Local. Not a secret: it opens nothing.</summary>
    public const string PlaceholderKey = "local";

    /// <summary>The signing region when a local endpoint is used without <c>AWS_REGION</c>.</summary>
    public const string LocalRegion = "us-east-1";

    #endregion

    #region Public methods

    /// <summary>The configured client. The SDK retries once; each read's own timeout bounds the total.</summary>
    /// <param name="options">The store's settings.</param>
    /// <returns>The client.</returns>
    public static IAmazonDynamoDB Create(DynamoStoreOptions options)
    {
        var config = ConfigFor(options);
        return CredentialsFor(options) is { } credentials
            ? new AmazonDynamoDBClient(credentials, config)
            : new AmazonDynamoDBClient(config);
    }

    /// <summary>The client configuration: the local endpoint with its signing region, or the AWS region.</summary>
    /// <param name="options">The store's settings.</param>
    /// <returns>The configuration.</returns>
    public static AmazonDynamoDBConfig ConfigFor(DynamoStoreOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var config = new AmazonDynamoDBConfig
        {
            Timeout = options.Timeout,
            MaxErrorRetry = 1,
        };
        if (options.UsesLocalEndpoint)
        {
            config.ServiceURL = options.ServiceUrl;
            config.AuthenticationRegion = string.IsNullOrWhiteSpace(options.Region) ? LocalRegion : options.Region;
        }
        else
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        }

        return config;
    }

    /// <summary>The placeholder credentials for a local endpoint, or null for the default chain.</summary>
    /// <param name="options">The store's settings.</param>
    /// <returns>The credentials, or null.</returns>
    public static AWSCredentials? CredentialsFor(DynamoStoreOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.UsesLocalEndpoint ? new BasicAWSCredentials(PlaceholderKey, PlaceholderKey) : null;
    }

    #endregion
}
