using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TeamPulse.Identity.Data;

namespace TeamPulse.Identity.Security;

/// <summary>
/// The sign-in throttle (FR-014, research R6, data-model.md section 3): 5 failures for one email
/// address from one client address within 15 minutes lock that pair for 15 minutes. Kept in
/// Postgres, so it holds across tasks and restarts.
/// </summary>
public sealed class SignInThrottle(IdentityDbContext db, TimeProvider time)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    /// <summary>Expired rows removed per failure, so the table stays small without a job.</summary>
    private const int CleanupBatch = 100;

    /// <summary>
    /// <c>SignInThrottle.throttle_key</c>: lowercase hex SHA-256 of the normalised email address, a
    /// <c>|</c> and the client address. Neither address is stored in readable form.
    /// </summary>
    public static string Key(string normalizedEmail, string clientAddress) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{normalizedEmail}|{clientAddress}")));

    /// <summary><c>LogEvent.attemptKey</c>: the first 16 characters of the throttle key.</summary>
    public static string AttemptKey(string throttleKey)
    {
        ArgumentNullException.ThrowIfNull(throttleKey);
        return throttleKey[..16];
    }

    public Task<bool> IsLockedAsync(string key, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return db.SignInThrottles.AsNoTracking()
            .AnyAsync(t => t.ThrottleKey == key && t.LockedUntil > now, cancellationToken);
    }

    /// <summary>
    /// Counts one failure in a single atomic upsert, so concurrent failures can't lose counts. A
    /// window older than 15 minutes starts again at 1. The fifth failure in a window sets the lock.
    /// </summary>
    public async Task RecordFailureAsync(string key, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var windowStart = now - Window;
        var lockedUntil = now + LockDuration;

        await db.Database.ExecuteSqlAsync(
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

    /// <summary>A successful sign-in forgets the pair's failures.</summary>
    public Task ClearAsync(string key, CancellationToken cancellationToken) =>
        db.SignInThrottles.Where(t => t.ThrottleKey == key).ExecuteDeleteAsync(cancellationToken);
}
