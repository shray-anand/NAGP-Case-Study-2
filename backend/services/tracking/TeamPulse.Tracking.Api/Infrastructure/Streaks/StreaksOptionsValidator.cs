using Microsoft.Extensions.Options;

namespace TeamPulse.Tracking.Infrastructure.Streaks;

/// <summary>Fails startup on invalid <c>Streaks__*</c> settings, naming the setting and never its value.</summary>
public sealed class StreaksOptionsValidator : IValidateOptions<StreaksOptions>
{
    #region Public methods

    /// <summary>Checks the table name, the endpoint, the timeout range and the region, and reports every failure.</summary>
    /// <param name="name">The options name, unused.</param>
    /// <param name="options">The bound options.</param>
    /// <returns>Success, or one message per failing setting.</returns>
    public ValidateOptionsResult Validate(string? name, StreaksOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.TableName))
        {
            failures.Add("Streaks__TableName must not be empty.");
        }

        if (options.UsesLocalEndpoint
            && (!Uri.TryCreate(options.ServiceUrl, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)))
        {
            failures.Add("Streaks__ServiceUrl must be an absolute http or https URL.");
        }

        if (options.TimeoutMs is < 200 or > 10000)
        {
            failures.Add("Streaks__TimeoutMs must be between 200 and 10000.");
        }

        if (!options.UsesLocalEndpoint && string.IsNullOrWhiteSpace(options.Region))
        {
            failures.Add("AWS_REGION is required when Streaks__ServiceUrl is not set.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    #endregion
}
