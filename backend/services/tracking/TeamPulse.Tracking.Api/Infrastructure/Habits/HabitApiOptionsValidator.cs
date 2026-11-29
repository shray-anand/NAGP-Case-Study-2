using Microsoft.Extensions.Options;

namespace TeamPulse.Tracking.Infrastructure.Habits;

/// <summary>Fails startup on missing or invalid <c>HabitApi__*</c> settings, naming the setting and never its value.</summary>
public sealed class HabitApiOptionsValidator : IValidateOptions<HabitApiOptions>
{
    #region Public methods

    /// <summary>Checks the base URL and the timeout range, and reports every failure.</summary>
    /// <param name="name">The options name, unused.</param>
    /// <param name="options">The bound options.</param>
    /// <returns>Success, or one message per failing setting.</returns>
    public ValidateOptionsResult Validate(string? name, HabitApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var url)
            || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            failures.Add("HabitApi__BaseUrl is required and must be an absolute http or https URL.");
        }

        if (options.TimeoutMs is < 500 or > 10000)
        {
            failures.Add("HabitApi__TimeoutMs must be between 500 and 10000.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    #endregion
}
