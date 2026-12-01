using Amazon;
using Amazon.DynamoDBv2;
using Amazon.Runtime;

namespace TeamPulse.Tracking.Infrastructure.Streaks;

/// <summary>
/// Builds the DynamoDB client for the streak store (specs/004-event-pipeline-streaks research R9).
/// Locally <c>Streaks__ServiceUrl</c> points at DynamoDB Local, which needs signed requests but ignores
/// the key, so fixed placeholder credentials are used. In AWS the region's endpoint and the default
/// credential chain (the ECS task role) apply. The code never branches on "local" beyond this.
/// </summary>
public static class StreakStoreClient
{
    #region Constants and fields

    /// <summary>The placeholder key for DynamoDB Local. Not a secret: it opens nothing.</summary>
    public const string PlaceholderKey = "local";

    #endregion

    #region Public methods

    /// <summary>The configured client. The SDK retries once; the read's own timeout bounds the total.</summary>
    /// <param name="options">The <c>Streaks__*</c> settings.</param>
    /// <returns>The client.</returns>
    public static IAmazonDynamoDB Create(StreaksOptions options)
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
            config.AuthenticationRegion = string.IsNullOrWhiteSpace(options.Region) ? "us-east-1" : options.Region;
            return new AmazonDynamoDBClient(new BasicAWSCredentials(PlaceholderKey, PlaceholderKey), config);
        }

        config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        return new AmazonDynamoDBClient(config);
    }

    #endregion
}
