using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>One captured log call, with its structured state and the scopes active at the time.</summary>
/// <param name="Category">The logger category, usually the full name of the type that logged.</param>
/// <param name="Level">The level the entry was logged at.</param>
/// <param name="EventId">The event ID and name, which tests match log events by.</param>
/// <param name="Message">The formatted message.</param>
/// <param name="Exception">The exception logged with the entry, if any.</param>
/// <param name="State">The structured properties of the message template.</param>
/// <param name="Scopes">The key-value pairs of every scope active when the entry was logged.</param>
public sealed record CapturedLog(
    string Category,
    LogLevel Level,
    EventId EventId,
    string Message,
    Exception? Exception,
    IReadOnlyList<KeyValuePair<string, object?>> State,
    IReadOnlyList<KeyValuePair<string, object?>> Scopes)
{
    #region Properties

    /// <summary>A structured property from the message template or the scopes.</summary>
    /// <param name="key">The property name, for example <c>reason</c> or <c>callerId</c>.</param>
    /// <returns>The first value found under <paramref name="key"/>, template state first; <c>null</c> when absent.</returns>
    public object? this[string key] =>
        State.Concat(Scopes).FirstOrDefault(p => p.Key == key).Value;

    /// <summary>Every captured text, for "this value never appears in the logs" checks.</summary>
    public string AllText =>
        string.Join('\n', new[] { Message, Exception?.ToString() ?? string.Empty }
            .Concat(State.Concat(Scopes).Select(p => $"{p.Key}={p.Value}")));

    #endregion
}
