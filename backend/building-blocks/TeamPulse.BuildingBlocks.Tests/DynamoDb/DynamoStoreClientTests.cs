using Amazon;
using Amazon.Runtime;
using TeamPulse.BuildingBlocks.DynamoDb;

namespace TeamPulse.BuildingBlocks.Tests.DynamoDb;

/// <summary>
/// The client for a store (specs/004-event-pipeline-streaks research R9, research R13): a local
/// endpoint uses that endpoint and the placeholder credentials <c>local</c>/<c>local</c>; without one,
/// the region's endpoint and the default credential chain.
/// </summary>
public sealed class DynamoStoreClientTests
{
    #region Tests

    /// <summary>With <c>ServiceUrl</c>, the endpoint, its signing region and the placeholder key are used.</summary>
    [Fact]
    public void A_local_endpoint_uses_the_placeholder_credentials()
    {
        var options = new DynamoStoreOptions { TableName = "t", ServiceUrl = "http://dynamodb-local:8000", TimeoutMs = 5000 };

        var config = DynamoStoreClient.ConfigFor(options);
        var credentials = Assert.IsType<BasicAWSCredentials>(DynamoStoreClient.CredentialsFor(options));
        using var client = DynamoStoreClient.Create(options);

        Assert.Equal("http://dynamodb-local:8000/", config.ServiceURL);
        Assert.Equal(DynamoStoreClient.LocalRegion, config.AuthenticationRegion);
        Assert.Equal(TimeSpan.FromMilliseconds(5000), config.Timeout);
        Assert.Equal(1, config.MaxErrorRetry);
        var key = credentials.GetCredentials();
        Assert.Equal("local", key.AccessKey);
        Assert.Equal("local", key.SecretKey);
        Assert.Equal("http://dynamodb-local:8000/", client.Config.ServiceURL);
    }

    /// <summary>A local endpoint signs for <c>AWS_REGION</c> when it is set.</summary>
    [Fact]
    public void A_local_endpoint_signs_for_the_configured_region()
    {
        var options = new DynamoStoreOptions { TableName = "t", ServiceUrl = "http://dynamodb-local:8000", Region = "eu-west-1" };

        Assert.Equal("eu-west-1", DynamoStoreClient.ConfigFor(options).AuthenticationRegion);
    }

    /// <summary>Without <c>ServiceUrl</c>, the region's endpoint and the default credential chain apply.</summary>
    [Fact]
    public void Without_an_endpoint_the_region_and_default_chain_apply()
    {
        var options = new DynamoStoreOptions { TableName = "t", Region = "eu-west-1" };

        var config = DynamoStoreClient.ConfigFor(options);

        Assert.Null(config.ServiceURL);
        Assert.Equal(RegionEndpoint.EUWest1, config.RegionEndpoint);
        Assert.Null(DynamoStoreClient.CredentialsFor(options));
    }

    #endregion
}
