using Microsoft.Extensions.Options;

namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>Fails startup on out-of-range <c>Outbox__*</c> settings, naming the setting and never its value.</summary>
public sealed class OutboxOptionsValidator : IValidateOptions<OutboxOptions>
{
    #region Public methods

    /// <summary>Checks both ranges and reports every failure.</summary>
    /// <param name="name">The options name, unused.</param>
    /// <param name="options">The bound options.</param>
    /// <returns>Success, or one message per failing setting.</returns>
    public ValidateOptionsResult Validate(string? name, OutboxOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (options.PollIntervalMs is < 100 or > 60000)
        {
            failures.Add("Outbox__PollIntervalMs must be between 100 and 60000.");
        }

        if (options.MaxBackoffMs is < 1000 or > 300000)
        {
            failures.Add("Outbox__MaxBackoffMs must be between 1000 and 300000.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    #endregion
}
