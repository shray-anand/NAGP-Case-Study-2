using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// Fails startup on invalid <c>Events__*</c> settings, naming the setting and never its value
/// (data-model.md section 7). A missing region fails here, at startup, not at the first publish.
/// </summary>
public sealed class EventsOptionsValidator : IValidateOptions<EventsOptions>
{
    #region Public methods

    /// <summary>Validates the bus name, the local endpoint and the region, and reports every failure.</summary>
    /// <param name="name">The options name, unused.</param>
    /// <param name="options">The bound options.</param>
    /// <returns>Success, or one message per failing setting.</returns>
    public ValidateOptionsResult Validate(string? name, EventsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.BusName))
        {
            failures.Add("Events__BusName must not be empty.");
        }

        if (options.UsesLocalEndpoint)
        {
            if (!Uri.TryCreate(options.ServiceUrl, UriKind.Absolute, out var url)
                || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
            {
                failures.Add("Events__ServiceUrl must be an absolute http or https URL.");
            }
        }
        else if (string.IsNullOrWhiteSpace(options.Region))
        {
            failures.Add($"{EventsOptions.RegionSetting} is required when Events__ServiceUrl is not set.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    #endregion
}
