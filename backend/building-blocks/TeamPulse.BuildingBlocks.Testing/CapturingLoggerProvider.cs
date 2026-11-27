using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>Collects every log call in memory, so tests can assert on log events.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    #region Constants and fields

    /// <summary>The captured entries, in the order they were logged; safe for concurrent requests.</summary>
    private readonly ConcurrentQueue<CapturedLog> _entries = new();

    /// <summary>The scopes the host shares with its loggers, replaced by <see cref="SetScopeProvider"/>.</summary>
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    #endregion

    #region Properties

    /// <summary>A snapshot of every entry captured so far.</summary>
    public IReadOnlyCollection<CapturedLog> Entries => _entries.ToArray();

    #endregion

    #region Public methods

    /// <summary>Entries whose event name is <paramref name="eventName"/>.</summary>
    /// <param name="eventName">The event name, for example <c>auth_failed</c>.</param>
    /// <returns>The matching entries, in the order they were logged.</returns>
    public IReadOnlyList<CapturedLog> WithEvent(string eventName) =>
        _entries.Where(e => e.EventId.Name == eventName).ToList();

    /// <summary>Forgets every captured entry, so a test can assert only on what follows.</summary>
    public void Clear() => _entries.Clear();

    /// <summary>Creates a logger that records into this provider.</summary>
    /// <param name="categoryName">The logger category.</param>
    /// <returns>A logger whose entries appear in <see cref="Entries"/>.</returns>
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, this);

    /// <summary>Uses the host's scope provider, so captured entries see the scopes the host pushes.</summary>
    /// <param name="scopeProvider">The host's scope provider.</param>
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    /// <summary>Does nothing: the provider holds no unmanaged resources, and entries stay readable after the host stops.</summary>
    public void Dispose()
    {
    }

    #endregion

    #region Nested types

    /// <summary>A logger that turns each call into a <see cref="CapturedLog"/> on its owner.</summary>
    /// <param name="category">The logger category.</param>
    /// <param name="owner">The provider that holds the entries and the scopes.</param>
    private sealed class CapturingLogger(string category, CapturingLoggerProvider owner) : ILogger
    {
        /// <summary>Pushes the scope onto the owner's shared scope provider.</summary>
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => owner._scopes.Push(state);

        /// <summary>Captures every level except <see cref="LogLevel.None"/>, so tests see debug entries too.</summary>
        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        /// <summary>Records the call with its structured state and the key-value pairs of every active scope.</summary>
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

    #endregion
}
