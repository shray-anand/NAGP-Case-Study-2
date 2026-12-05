using Microsoft.Extensions.Options;

namespace TeamPulse.Notification.Delivery;

/// <summary>
/// Stops startup when a <c>NotificationLog__*</c> setting is invalid (data-model.md section 14).
/// Messages name the setting, never its value.
/// </summary>
public sealed class NotificationLogOptionsValidator : IValidateOptions<NotificationLogOptions>
{
    #region Public methods

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, NotificationLogOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        switch (options.Target)
        {
            case NotificationLogOptions.OtlpTarget:
                if (!IsHttpUrl(options.OtlpEndpoint))
                {
                    failures.Add($"{NotificationLogOptions.OtlpEndpointSetting} must be an absolute http(s) URL when NotificationLog__Target is otlp.");
                }

                break;
            case NotificationLogOptions.CloudWatchTarget:
                if (string.IsNullOrWhiteSpace(options.LogGroupName))
                {
                    failures.Add("NotificationLog__LogGroupName is required when NotificationLog__Target is cloudwatch.");
                }

                break;
            case null or "":
                failures.Add("NotificationLog__Target is required (otlp or cloudwatch).");
                break;
            default:
                failures.Add("NotificationLog__Target must be otlp or cloudwatch.");
                break;
        }

        if (options.FlushTimeoutMs is < NotificationLogOptions.MinFlushTimeoutMs or > NotificationLogOptions.MaxFlushTimeoutMs)
        {
            failures.Add($"NotificationLog__FlushTimeoutMs must be between {NotificationLogOptions.MinFlushTimeoutMs} and {NotificationLogOptions.MaxFlushTimeoutMs}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    #endregion

    #region Private methods

    /// <summary>Whether <paramref name="value"/> is an absolute http or https URL.</summary>
    private static bool IsHttpUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    #endregion
}
