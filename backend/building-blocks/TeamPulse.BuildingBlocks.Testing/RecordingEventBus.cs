using System.Collections.Concurrent;
using TeamPulse.BuildingBlocks.Persistence.Outbox;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// A fake <see cref="IEventBusClient"/> that records every accepted entry (specs/003-habits-activity-logging
/// research R15). Tests make it fail every call to simulate a bus outage, fail selected detail types
/// with an error code, and switch it back with <see cref="Recover"/>.
/// </summary>
public sealed class RecordingEventBus : IEventBusClient
{
    #region Constants and fields

    /// <summary>The accepted entries, in the order the bus received them.</summary>
    private readonly ConcurrentQueue<BusEntry> _accepted = new();

    /// <summary>Error codes per detail type, for entries the bus refuses one by one.</summary>
    private readonly ConcurrentDictionary<string, string> _entryFailures = new(StringComparer.Ordinal);

    /// <summary>Whether every call fails as a whole.</summary>
    private volatile bool _callsFail;

    /// <summary>Calls made so far, accepted or not.</summary>
    private int _calls;

    #endregion

    #region Properties

    /// <summary>A snapshot of every accepted entry, in arrival order.</summary>
    public IReadOnlyList<BusEntry> Entries => _accepted.ToArray();

    /// <summary>Calls made so far, including failed ones.</summary>
    public int Calls => Volatile.Read(ref _calls);

    #endregion

    #region Public methods

    /// <summary>Makes every following call fail as a whole, like a bus that is down.</summary>
    public void FailEveryCall() => _callsFail = true;

    /// <summary>Makes the bus refuse every entry of <paramref name="detailType"/> with <paramref name="errorCode"/>.</summary>
    /// <param name="detailType">The detail type to refuse.</param>
    /// <param name="errorCode">The error code to answer with.</param>
    public void FailEntries(string detailType, string errorCode) => _entryFailures[detailType] = errorCode;

    /// <summary>Accepts everything again.</summary>
    public void Recover()
    {
        _callsFail = false;
        _entryFailures.Clear();
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<BusEntryResult>> PutEventsAsync(IReadOnlyList<BusEntry> entries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        Interlocked.Increment(ref _calls);
        if (_callsFail)
        {
            throw new HttpRequestException("The recording bus is failing every call.");
        }

        var results = new List<BusEntryResult>(entries.Count);
        foreach (var entry in entries)
        {
            if (_entryFailures.TryGetValue(entry.DetailType, out var code))
            {
                results.Add(new BusEntryResult(code));
            }
            else
            {
                _accepted.Enqueue(entry);
                results.Add(BusEntryResult.Accepted);
            }
        }

        return Task.FromResult<IReadOnlyList<BusEntryResult>>(results);
    }

    /// <summary>
    /// Waits until the accepted entries satisfy <paramref name="condition"/>, polling every 50 ms.
    /// </summary>
    /// <param name="condition">The condition on the accepted entries.</param>
    /// <param name="timeout">How long to wait.</param>
    /// <returns>The accepted entries once the condition holds.</returns>
    /// <exception cref="TimeoutException">The condition didn't hold in time.</exception>
    public async Task<IReadOnlyList<BusEntry>> WaitForAsync(Func<IReadOnlyList<BusEntry>, bool> condition, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            var entries = Entries;
            if (condition(entries))
            {
                return entries;
            }

            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException(
                    $"The bus didn't receive the expected events within {timeout.TotalSeconds:0.#} s; it has {entries.Count}: "
                    + string.Join(", ", entries.Select(e => e.DetailType)));
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Waits until at least <paramref name="count"/> entries of <paramref name="detailType"/> arrived.</summary>
    /// <param name="detailType">The detail type.</param>
    /// <param name="count">How many to wait for.</param>
    /// <param name="timeout">How long to wait; 10 s (SC-004) when null.</param>
    /// <returns>The entries of that type.</returns>
    public async Task<IReadOnlyList<BusEntry>> WaitForAsync(string detailType, int count = 1, TimeSpan? timeout = null)
    {
        var entries = await WaitForAsync(
            all => all.Count(e => e.DetailType == detailType) >= count,
            timeout ?? TimeSpan.FromSeconds(10));
        return entries.Where(e => e.DetailType == detailType).ToList();
    }

    #endregion
}
