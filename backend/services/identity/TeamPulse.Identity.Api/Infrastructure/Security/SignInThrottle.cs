using Microsoft.EntityFrameworkCore;
using TeamPulse.Identity.Application.Abstractions;
using TeamPulse.Identity.Infrastructure.Persistence;

namespace TeamPulse.Identity.Infrastructure.Security;

/// <summary>
/// The Postgres <see cref="ISignInThrottle"/> (FR-014, research R6, data-model.md section 3). Kept
/// in the database, so it holds across tasks and restarts.
/// </summary>
public sealed class SignInThrottle : ISignInThrottle
{
    #region Constants and fields

    /// <summary>Failures in one window that set the lock.</summary>
    public const int MaxFailures = 5;

    /// <summary>The window failures are counted in.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    /// <summary>How long a lock lasts.</summary>
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    /// <summary>Expired rows removed per failure, so the table stays small without a job.</summary>
    private const int CleanupBatch = 100;

    /// <summary>The request's context.</summary>
    private readonly IdentityDbContext _db;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Creates the throttle.</summary>
    /// <param name="db">The request's context.</param>
    /// <param name="time">The clock.</param>
    public SignInThrottle(IdentityDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<bool> IsLockedAsync(string key, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        return _db.SignInThrottles.AsNoTracking()
            .AnyAsync(t => t.ThrottleKey == key && t.LockedUntil > now, cancellationToken);
    }

    /// <summary>
    /// Counts one failure in a single atomic upsert, so concurrent failures can't lose counts. A
    /// window older than 15 minutes starts again at 1. The fifth failure in a window sets the lock.
    /// </summary>
    /// <param name="key">The throttle key.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>A task that completes when the failure is counted.</returns>
    public async Task RecordFailureAsync(string key, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var windowStart = now - Window;
        var lockedUntil = now + LockDuration;

        await _db.Database.ExecuteSqlAsync(
            $"""
            DELETE FROM sign_in_throttles
            WHERE throttle_key IN (
                SELECT throttle_key FROM sign_in_throttles
                WHERE window_started_at <= {windowStart} AND (locked_until IS NULL OR locked_until <= {now})
                LIMIT {CleanupBatch});

            INSERT INTO sign_in_throttles AS t (throttle_key, failure_count, window_started_at, locked_until)
            VALUES ({key}, 1, {now}, NULL)
            ON CONFLICT (throttle_key) DO UPDATE SET
                failure_count = CASE WHEN t.window_started_at <= {windowStart} THEN 1 ELSE t.failure_count + 1 END,
                window_started_at = CASE WHEN t.window_started_at <= {windowStart} THEN {now} ELSE t.window_started_at END,
                locked_until = CASE
                    WHEN t.window_started_at > {windowStart} AND t.failure_count + 1 >= {MaxFailures} THEN {lockedUntil}
                    ELSE NULL END;
            """,
            cancellationToken);
    }

    /// <inheritdoc />
    public Task ClearAsync(string key, CancellationToken cancellationToken) =>
        _db.SignInThrottles.Where(t => t.ThrottleKey == key).ExecuteDeleteAsync(cancellationToken);

    #endregion
}
