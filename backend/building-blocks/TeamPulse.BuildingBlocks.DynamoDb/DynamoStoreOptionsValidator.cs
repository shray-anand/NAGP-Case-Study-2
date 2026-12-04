using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.DynamoDb;

/// <summary>
/// Fails startup on invalid store settings, naming the setting (<c>Streaks__TimeoutMs</c>) and never
/// its value. The options name is the configuration section, so each store's messages carry its own
/// prefix.
/// </summary>
public sealed class DynamoStoreOptionsValidator : IValidateOptions<DynamoStoreOptions>
{
    #region Constants and fields

    /// <summary>The prefix when the options have no name, which no registration produces.</summary>
    private const string UnnamedSection = "DynamoStore";

    #endregion

    #region Public methods

    /// <summary>Checks the table name, the endpoint, the timeout range and the region, and reports every failure.</summary>
    /// <param name="name">The options name: the configuration section.</param>
    /// <param name="options">The bound options.</param>
    /// <returns>Success, or one message per failing setting.</returns>
    public ValidateOptionsResult Validate(string? name, DynamoStoreOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var section = string.IsNullOrEmpty(name) ? UnnamedSection : name;
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.TableName))
        {
            failures.Add($"{section}__TableName must not be empty.");
        }

        if (options.UsesLocalEndpoint
            && (!Uri.TryCreate(options.ServiceUrl, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)))
        {
            failures.Add($"{section}__ServiceUrl must be an absolute http or https URL.");
        }

        if (options.TimeoutMs is < DynamoStoreOptions.MinTimeoutMs or > DynamoStoreOptions.MaxTimeoutMs)
        {
            failures.Add($"{section}__TimeoutMs must be between {DynamoStoreOptions.MinTimeoutMs} and {DynamoStoreOptions.MaxTimeoutMs}.");
        }

        if (!options.UsesLocalEndpoint && string.IsNullOrWhiteSpace(options.Region))
        {
            failures.Add($"{DynamoStoreOptions.RegionSetting} is required when {section}__ServiceUrl is not set.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    #endregion
}
