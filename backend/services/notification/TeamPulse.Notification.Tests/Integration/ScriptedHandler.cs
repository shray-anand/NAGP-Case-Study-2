using System.Collections.Concurrent;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// A test handler for <c>HabitCreated</c> that runs a scripted behaviour and records every call and
/// the most calls in flight at once, for the queue consumer tests (research R3).
/// </summary>
/// <param name="behaviour">What each call does.</param>
public sealed class ScriptedHandler(Func<EventMessage, CancellationToken, Task<ProcessingOutcome>> behaviour) : IEventHandler
{
    #region Constants and fields

    /// <summary>The events handled, in call order.</summary>
    private readonly ConcurrentQueue<EventMessage> _calls = new();

    /// <summary>Guards the counters.</summary>
    private readonly Lock _gate = new();

    /// <summary>Calls in flight.</summary>
    private int _running;

    /// <summary>The most calls in flight at once.</summary>
    private int _maxRunning;

    #endregion

    #region Properties

    /// <inheritdoc />
    public IReadOnlyList<(string Source, string DetailType)> Handles { get; } = [(EventCatalog.HabitSource, "HabitCreated")];

    /// <summary>The events handled, in call order.</summary>
    public IReadOnlyList<EventMessage> Calls => [.. _calls];

    /// <summary>The most calls in flight at once.</summary>
    public int MaxRunning
    {
        get
        {
            lock (_gate)
            {
                return _maxRunning;
            }
        }
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        _calls.Enqueue(message);
        lock (_gate)
        {
            _running++;
            _maxRunning = Math.Max(_maxRunning, _running);
        }

        try
        {
            return await behaviour(message, cancellationToken);
        }
        finally
        {
            lock (_gate)
            {
                _running--;
            }
        }
    }

    #endregion
}
