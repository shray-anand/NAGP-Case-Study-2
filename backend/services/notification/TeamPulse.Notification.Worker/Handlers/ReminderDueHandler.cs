using System.Diagnostics;
using System.Runtime.ExceptionServices;
using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Rules;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Handlers;

/// <summary>
/// <c>ReminderDue</c>: the reminder run for the UTC date of <c>scheduledAt</c> (research R6,
/// data-model.md section 7). A run more than 7 days old is stale. Otherwise every member with an
/// open habit gets one reminder through the claim protocol, at most 8 at once, so a run that is
/// repeated, or retried after failing half-way, reminds nobody twice.
/// </summary>
public sealed class ReminderDueHandler : IEventHandler
{
    #region Constants and fields

    /// <summary>How many days back a run still delivers.</summary>
    public const int StaleAfterDays = 7;

    /// <summary>How many members are reminded at once.</summary>
    public const int MaxDeliveriesInFlight = 8;

    /// <summary>The habit records.</summary>
    private readonly HabitRecords _habits;

    /// <summary>The logged days.</summary>
    private readonly LoggedDays _days;

    /// <summary>Delivers each reminder once.</summary>
    private readonly NotificationDeliverer _deliverer;

    /// <summary>The worker's clock, for the stale rule.</summary>
    private readonly TimeProvider _time;

    /// <summary>The worker's operational logger.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="habits">The habit records.</param>
    /// <param name="days">The logged days.</param>
    /// <param name="deliverer">Delivers each reminder once.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggerFactory">Creates the <see cref="NotificationLog.Category"/> logger.</param>
    public ReminderDueHandler(HabitRecords habits, LoggedDays days, NotificationDeliverer deliverer, TimeProvider time, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(habits);
        ArgumentNullException.ThrowIfNull(days);
        ArgumentNullException.ThrowIfNull(deliverer);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _habits = habits;
        _days = days;
        _deliverer = deliverer;
        _time = time;
        _logger = loggerFactory.CreateLogger(NotificationLog.Category);
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public IReadOnlyList<(string Source, string DetailType)> Handles { get; } = [(EventCatalog.SchedulerSource, "ReminderDue")];

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var started = Stopwatch.GetTimestamp();
        var day = message.DataAs<ReminderDueData>().Day;
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        if (day < today.AddDays(-StaleAfterDays))
        {
            return ProcessingOutcome.Stale;
        }

        var habits = await _habits.ListAsync(cancellationToken);
        var logged = await _days.HabitsLoggedOnAsync(day, cancellationToken);
        var plan = ReminderPlan.For(day, habits, logged);

        var reminded = 0;
        var alreadyReminded = 0;
        Exception? failure = null;

        // After the first failure no new delivery starts, but those in flight finish rather than
        // being cancelled, so none leaves a claim held for its lease: the retry then reminds only
        // the members who weren't reminded yet.
        await Parallel.ForEachAsync(
            plan,
            new ParallelOptions { MaxDegreeOfParallelism = MaxDeliveriesInFlight, CancellationToken = cancellationToken },
            async (member, _) =>
            {
                if (Volatile.Read(ref failure) is not null)
                {
                    return;
                }

                try
                {
                    var entry = NotificationEntry.Reminder(message, member.UserId, day, member.OpenHabits);
                    if (await _deliverer.DeliverAsync(entry, cancellationToken) == DeliveryResult.Delivered)
                    {
                        Interlocked.Increment(ref reminded);
                    }
                    else
                    {
                        Interlocked.Increment(ref alreadyReminded);
                    }
                }
                catch (Exception exception)
                {
                    Interlocked.CompareExchange(ref failure, exception, null);
                }
            });

        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }

        NotificationLog.ReminderRunCompleted(
            _logger,
            NotificationIds.Date(day),
            plan.Count,
            reminded,
            alreadyReminded,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            message.CorrelationId);
        return reminded > 0 ? ProcessingOutcome.Applied : ProcessingOutcome.Unchanged;
    }

    #endregion
}
