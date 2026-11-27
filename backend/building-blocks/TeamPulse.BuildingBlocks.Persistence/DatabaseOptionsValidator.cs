using Microsoft.Extensions.Options;
using Npgsql;

namespace TeamPulse.BuildingBlocks.Persistence;

/// <summary>Fails startup on missing or invalid database settings, naming the setting and never its value.</summary>
public sealed class DatabaseOptionsValidator : IValidateOptions<DatabaseOptions>
{
    #region Public methods

    /// <summary>Validates every <c>Database__*</c> setting and reports all failures at once.</summary>
    /// <param name="name">The options name, unused: there is one database per service.</param>
    /// <param name="options">The bound options.</param>
    /// <returns>Success, or one message per failing setting.</returns>
    public ValidateOptionsResult Validate(string? name, DatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        Require(options.Host, "Database__Host", failures);
        Require(options.Name, "Database__Name", failures);
        Require(options.Username, "Database__Username", failures);
        Require(options.Password, "Database__Password", failures);

        if (options.Port is < 1 or > 65535)
        {
            failures.Add("Database__Port must be between 1 and 65535.");
        }

        if (!Enum.TryParse<SslMode>(options.SslMode, ignoreCase: true, out _) || int.TryParse(options.SslMode, out _))
        {
            failures.Add($"Database__SslMode must be one of {string.Join(", ", Enum.GetNames<SslMode>())}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    #endregion

    #region Private methods

    /// <summary>Adds a failure when a required setting is empty.</summary>
    private static void Require(string value, string setting, List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add($"{setting} is required.");
        }
    }

    #endregion
}
