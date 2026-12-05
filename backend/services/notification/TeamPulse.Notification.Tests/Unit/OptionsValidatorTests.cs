using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Messaging;

namespace TeamPulse.Notification.Tests.Unit;

/// <summary>
/// Data-model.md section 14: every rule for the <c>Queue__*</c> and <c>NotificationLog__*</c>
/// settings stops startup with a message naming the setting, never its value.
/// </summary>
public sealed class OptionsValidatorTests
{
    #region Constants and fields

    /// <summary>A value that must never appear in a message.</summary>
    private const string Secretish = "zz-value-zz";

    #endregion

    #region Tests

    /// <summary>The local settings and the AWS settings are valid.</summary>
    [Fact]
    public void Local_and_aws_queue_settings_are_valid()
    {
        Assert.True(Validate(LocalQueue()).Succeeded);
        Assert.True(Validate(new QueueOptions { Url = "https://sqs.us-east-1.amazonaws.com/1/notification", DeadLetterUrl = "https://sqs.us-east-1.amazonaws.com/1/notification-dlq", Region = "us-east-1" }).Succeeded);
    }

    /// <summary>Each invalid queue setting names itself and never its value.</summary>
    /// <param name="setting">The setting expected in the message.</param>
    [Theory]
    [InlineData("Queue__Url")]
    [InlineData("Queue__DeadLetterUrl")]
    [InlineData("Queue__ServiceUrl")]
    [InlineData("AWS_REGION")]
    [InlineData("Queue__MaxConcurrency")]
    [InlineData("Queue__WaitTimeSeconds")]
    [InlineData("Queue__VisibilityTimeoutSeconds")]
    public void Each_invalid_queue_setting_is_named(string setting)
    {
        var options = LocalQueue();
        switch (setting)
        {
            case "Queue__Url":
                options.Url = Secretish;
                break;
            case "Queue__DeadLetterUrl":
                options.DeadLetterUrl = null;
                break;
            case "Queue__ServiceUrl":
                options.ServiceUrl = "ftp://" + Secretish;
                break;
            case "AWS_REGION":
                options.ServiceUrl = null;
                options.Region = null;
                break;
            case "Queue__MaxConcurrency":
                options.MaxConcurrency = 51;
                break;
            case "Queue__WaitTimeSeconds":
                options.WaitTimeSeconds = 21;
                break;
            case "Queue__VisibilityTimeoutSeconds":
                options.VisibilityTimeoutSeconds = 29;
                break;
        }

        var result = Validate(options);
        Assert.True(result.Failed);
        var failure = Assert.Single(result.Failures!);
        Assert.Contains(setting, failure, StringComparison.Ordinal);
        Assert.DoesNotContain(Secretish, failure, StringComparison.Ordinal);
    }

    /// <summary>The bounds themselves are allowed.</summary>
    [Fact]
    public void Queue_bounds_are_inclusive()
    {
        var low = LocalQueue();
        low.MaxConcurrency = 1;
        low.WaitTimeSeconds = 0;
        low.VisibilityTimeoutSeconds = 30;
        var high = LocalQueue();
        high.MaxConcurrency = 50;
        high.WaitTimeSeconds = 20;
        high.VisibilityTimeoutSeconds = 600;

        Assert.True(Validate(low).Succeeded);
        Assert.True(Validate(high).Succeeded);
    }

    /// <summary>The otlp and cloudwatch targets with what each needs are valid.</summary>
    [Fact]
    public void Both_targets_are_valid_with_what_they_need()
    {
        Assert.True(Validate(new NotificationLogOptions { Target = "otlp", OtlpEndpoint = "http://otel-collector:4317" }).Succeeded);
        Assert.True(Validate(new NotificationLogOptions { Target = "cloudwatch", LogGroupName = "/teampulse/notifications" }).Succeeded);
    }

    /// <summary>Each invalid notification log setting names itself and never its value.</summary>
    /// <param name="setting">The setting expected in the message.</param>
    /// <param name="target">The target.</param>
    /// <param name="endpoint">The OTLP endpoint.</param>
    /// <param name="logGroup">The log group.</param>
    /// <param name="flushMs">The flush timeout.</param>
    [Theory]
    [InlineData("NotificationLog__Target", null, null, null, 5000)]
    [InlineData("NotificationLog__Target", Secretish, null, null, 5000)]
    [InlineData("OTEL_EXPORTER_OTLP_ENDPOINT", "otlp", null, null, 5000)]
    [InlineData("OTEL_EXPORTER_OTLP_ENDPOINT", "otlp", Secretish, null, 5000)]
    [InlineData("NotificationLog__LogGroupName", "cloudwatch", null, null, 5000)]
    [InlineData("NotificationLog__FlushTimeoutMs", "cloudwatch", null, "/g", 499)]
    [InlineData("NotificationLog__FlushTimeoutMs", "cloudwatch", null, "/g", 30001)]
    public void Each_invalid_log_setting_is_named(string setting, string? target, string? endpoint, string? logGroup, int flushMs)
    {
        var result = Validate(new NotificationLogOptions { Target = target, OtlpEndpoint = endpoint, LogGroupName = logGroup, FlushTimeoutMs = flushMs });

        Assert.True(result.Failed);
        var failure = Assert.Single(result.Failures!);
        Assert.Contains(setting, failure, StringComparison.Ordinal);
        Assert.DoesNotContain(Secretish, failure, StringComparison.Ordinal);
    }

    #endregion

    #region Private methods

    /// <summary>The local queue settings.</summary>
    private static QueueOptions LocalQueue() => new()
    {
        Url = "http://elasticmq:9324/000000000000/notification",
        DeadLetterUrl = "http://elasticmq:9324/000000000000/notification-dlq",
        ServiceUrl = "http://elasticmq:9324",
    };

    /// <summary>Validates queue settings.</summary>
    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(QueueOptions options) =>
        new QueueOptionsValidator().Validate(null, options);

    /// <summary>Validates notification log settings.</summary>
    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(NotificationLogOptions options) =>
        new NotificationLogOptionsValidator().Validate(null, options);

    #endregion
}
