using TeamPulse.BuildingBlocks.DynamoDb;

namespace TeamPulse.BuildingBlocks.Tests.DynamoDb;

/// <summary>
/// The store settings are checked at startup and named by their section (research R13,
/// specs/005-challenges-leaderboards-badges data-model.md section 17 <c>Progress__TimeoutMs</c>, and
/// Tracking's <c>Streaks__TimeoutMs</c>): the table name, the endpoint, the timeout range and the region.
/// </summary>
public sealed class DynamoStoreOptionsValidatorTests
{
    #region Tests

    /// <summary>A local endpoint with a table and the default timeout is valid without a region.</summary>
    [Fact]
    public void Local_settings_are_valid()
    {
        var result = new DynamoStoreOptionsValidator().Validate("Progress", Options(serviceUrl: "http://dynamodb-local:8000"));

        Assert.True(result.Succeeded);
    }

    /// <summary>In AWS (no endpoint) a region is enough.</summary>
    [Fact]
    public void Aws_settings_need_only_a_region()
    {
        var result = new DynamoStoreOptionsValidator().Validate("Progress", Options(region: "eu-west-1"));

        Assert.True(result.Succeeded);
    }

    /// <summary>An empty table name fails, named by the section.</summary>
    [Fact]
    public void The_table_name_is_required()
    {
        var result = new DynamoStoreOptionsValidator().Validate("Progress", Options(table: " ", serviceUrl: "http://dynamodb-local:8000"));

        Assert.Contains("Progress__TableName must not be empty.", result.Failures!);
    }

    /// <summary>The endpoint, when set, must be an absolute http or https URL.</summary>
    /// <param name="serviceUrl">An invalid endpoint.</param>
    [Theory]
    [InlineData("dynamodb-local:8000")]
    [InlineData("/relative")]
    [InlineData("ftp://dynamodb-local")]
    public void The_endpoint_must_be_an_absolute_http_url(string serviceUrl)
    {
        var result = new DynamoStoreOptionsValidator().Validate("Streaks", Options(serviceUrl: serviceUrl));

        Assert.Contains("Streaks__ServiceUrl must be an absolute http or https URL.", result.Failures!);
    }

    /// <summary>The timeout is accepted from 200 to 10000 ms and refused just outside.</summary>
    /// <param name="timeoutMs">The timeout.</param>
    /// <param name="valid">Whether it is in range.</param>
    [Theory]
    [InlineData(199, false)]
    [InlineData(200, true)]
    [InlineData(10000, true)]
    [InlineData(10001, false)]
    public void The_timeout_is_200_to_10000_ms(int timeoutMs, bool valid)
    {
        var options = Options(serviceUrl: "http://dynamodb-local:8000");
        options.TimeoutMs = timeoutMs;

        var result = new DynamoStoreOptionsValidator().Validate("Progress", options);

        Assert.Equal(valid, result.Succeeded);
        if (!valid)
        {
            Assert.Contains("Progress__TimeoutMs must be between 200 and 10000.", result.Failures!);
        }
    }

    /// <summary>Without an endpoint and without a region, startup fails naming <c>AWS_REGION</c>.</summary>
    [Fact]
    public void Aws_settings_without_a_region_fail()
    {
        var result = new DynamoStoreOptionsValidator().Validate("Progress", Options());

        Assert.Contains("AWS_REGION is required when Progress__ServiceUrl is not set.", result.Failures!);
    }

    /// <summary>Every failure is reported at once, and none contains a setting's value.</summary>
    [Fact]
    public void Every_failure_is_reported_without_values()
    {
        var options = Options(table: string.Empty, serviceUrl: "not a url secret-value");
        options.TimeoutMs = 5;

        var result = new DynamoStoreOptionsValidator().Validate("Progress", options);

        Assert.Equal(3, result.Failures!.Count());
        Assert.DoesNotContain(result.Failures!, f => f.Contains("secret-value", StringComparison.Ordinal));
    }

    #endregion

    #region Private methods

    /// <summary>Options with the given values and the default timeout.</summary>
    private static DynamoStoreOptions Options(string table = "challenge-progress", string? serviceUrl = null, string? region = null) =>
        new() { TableName = table, ServiceUrl = serviceUrl, Region = region };

    #endregion
}
