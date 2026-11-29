using System.Collections.Concurrent;
using TeamPulse.BuildingBlocks.Persistence.Outbox;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// Collects the sensitive values a test uses (habit names, descriptions, tokens) and fails when any
/// captured log entry or recorded event contains one (SC-007, specs/003-habits-activity-logging
/// research R15). Values are compared ordinally, ignoring case. Failure messages name the entry,
/// never the value, so a leak doesn't leak again into the test output.
/// </summary>
public sealed class SensitiveValueScan
{
    #region Constants and fields

    /// <summary>The registered values; shorter values are ignored because they match by chance.</summary>
    private readonly ConcurrentDictionary<string, byte> _values = new(StringComparer.OrdinalIgnoreCase);

    #endregion

    #region Properties

    /// <summary>How many values are registered.</summary>
    public int Count => _values.Count;

    #endregion

    #region Public methods

    /// <summary>Registers <paramref name="value"/> and returns it, so callers can register inline.</summary>
    /// <param name="value">The sensitive value; at least 6 characters.</param>
    /// <returns>The same value.</returns>
    public string Register(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        if (value.Length < 6)
        {
            throw new ArgumentException("Register values of at least 6 characters, so matches can't be chance.", nameof(value));
        }

        _values.TryAdd(value, 0);
        return value;
    }

    /// <summary>Registers a bearer token and its signature segment.</summary>
    /// <param name="token">The compact JWT.</param>
    /// <returns>The same token.</returns>
    public string RegisterToken(string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        Register(token);
        Register(token[(token.LastIndexOf('.') + 1)..]);
        return token;
    }

    /// <summary>The leaks found, one line per entry, naming the entry but never the value.</summary>
    /// <param name="logs">The captured log entries.</param>
    /// <param name="events">The recorded bus entries.</param>
    /// <returns>One description per entry that contains a registered value; empty when clean.</returns>
    public IReadOnlyList<string> FindLeaks(IEnumerable<CapturedLog> logs, IEnumerable<BusEntry> events)
    {
        ArgumentNullException.ThrowIfNull(logs);
        ArgumentNullException.ThrowIfNull(events);
        var values = _values.Keys.ToList();
        var leaks = new List<string>();
        foreach (var entry in logs)
        {
            var text = entry.AllText;
            var count = values.Count(v => text.Contains(v, StringComparison.OrdinalIgnoreCase));
            if (count > 0)
            {
                leaks.Add($"log [{entry.Category} {entry.EventId.Name ?? entry.EventId.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)}] contains {count} sensitive value(s)");
            }
        }

        foreach (var entry in events)
        {
            var text = $"{entry.Source}\n{entry.DetailType}\n{entry.Detail}";
            var count = values.Count(v => text.Contains(v, StringComparison.OrdinalIgnoreCase));
            if (count > 0)
            {
                leaks.Add($"event [{entry.DetailType}] contains {count} sensitive value(s)");
            }
        }

        return leaks;
    }

    /// <summary>Fails when any captured log entry or recorded event contains a registered value.</summary>
    /// <param name="logs">The captured log entries.</param>
    /// <param name="events">The recorded bus entries.</param>
    /// <exception cref="InvalidOperationException">At least one entry contains a registered value.</exception>
    public void AssertClean(IEnumerable<CapturedLog> logs, IEnumerable<BusEntry> events)
    {
        var leaks = FindLeaks(logs, events);
        if (leaks.Count > 0)
        {
            throw new InvalidOperationException(
                $"SC-007: {leaks.Count} entries contain sensitive test values:\n{string.Join('\n', leaks)}");
        }
    }

    #endregion
}
