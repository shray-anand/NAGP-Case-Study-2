using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>One captured log call, with its structured state and the scopes active at the time.</summary>
public sealed record CapturedLog(
    string Category,
    LogLevel Level,
    EventId EventId,
    string Message,
    Exception? Exception,
    IReadOnlyList<KeyValuePair<string, object?>> State,
    IReadOnlyList<KeyValuePair<string, object?>> Scopes)
{
    /// <summary>A structured property from the message template or the scopes.</summary>
    public object? this[string key] =>
        State.Concat(Scopes).FirstOrDefault(p => p.Key == key).Value;

    /// <summary>Every captured text, for "this value never appears in the logs" checks.</summary>
    public string AllText =>
        string.Join('\n', new[] { Message, Exception?.ToString() ?? string.Empty }
            .Concat(State.Concat(Scopes).Select(p => $"{p.Key}={p.Value}")));
}

/// <summary>Collects every log call in memory, so tests can assert on log events.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private readonly ConcurrentQueue<CapturedLog> _entries = new();
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public IReadOnlyCollection<CapturedLog> Entries => _entries.ToArray();

    /// <summary>Entries whose event name is <paramref name="eventName"/>.</summary>
    public IReadOnlyList<CapturedLog> WithEvent(string eventName) =>
        _entries.Where(e => e.EventId.Name == eventName).ToList();

    public void Clear() => _entries.Clear();

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, this);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(string category, CapturingLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => owner._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var scopes = new List<KeyValuePair<string, object?>>();
            owner._scopes.ForEachScope(
                static (scope, list) =>
                {
                    if (scope is IEnumerable<KeyValuePair<string, object?>> pairs)
                    {
                        list.AddRange(pairs);
                    }
                },
                scopes);

            var properties = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
            owner._entries.Enqueue(new CapturedLog(
                category, logLevel, eventId, formatter(state, exception), exception, properties.ToList(), scopes));
        }
    }
}
