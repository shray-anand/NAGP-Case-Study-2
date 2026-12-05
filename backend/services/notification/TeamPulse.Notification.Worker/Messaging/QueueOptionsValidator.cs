using Microsoft.Extensions.Options;

namespace TeamPulse.Notification.Messaging;

/// <summary>
/// Stops startup when a <c>Queue__*</c> setting is invalid (data-model.md section 14). Messages
/// name the setting, never its value.
/// </summary>
public sealed class QueueOptionsValidator : IValidateOptions<QueueOptions>
{
    #region Public methods

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, QueueOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (!IsHttpUrl(options.Url))
        {
            failures.Add("Queue__Url is required and must be an absolute http(s) URL.");
        }

        if (!IsHttpUrl(options.DeadLetterUrl))
        {
            failures.Add("Queue__DeadLetterUrl is required and must be an absolute http(s) URL.");
        }

        if (options.UsesLocalEndpoint && !IsHttpUrl(options.ServiceUrl))
        {
            failures.Add("Queue__ServiceUrl must be an absolute http(s) URL when set.");
        }

        if (!options.UsesLocalEndpoint && string.IsNullOrWhiteSpace(options.Region))
        {
            failures.Add($"{QueueOptions.RegionSetting} is required when Queue__ServiceUrl is not set.");
        }

        if (options.MaxConcurrency is < QueueOptions.MinMaxConcurrency or > QueueOptions.MaxMaxConcurrency)
        {
            failures.Add($"Queue__MaxConcurrency must be between {QueueOptions.MinMaxConcurrency} and {QueueOptions.MaxMaxConcurrency}.");
        }

        if (options.WaitTimeSeconds is < 0 or > QueueOptions.DefaultWaitTimeSeconds)
        {
            failures.Add($"Queue__WaitTimeSeconds must be between 0 and {QueueOptions.DefaultWaitTimeSeconds}.");
        }

        if (options.VisibilityTimeoutSeconds is < QueueOptions.MinVisibilityTimeoutSeconds or > QueueOptions.MaxVisibilityTimeoutSeconds)
        {
            failures.Add(
                $"Queue__VisibilityTimeoutSeconds must be between {QueueOptions.MinVisibilityTimeoutSeconds} and {QueueOptions.MaxVisibilityTimeoutSeconds}.");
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
