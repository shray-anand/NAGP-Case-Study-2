namespace TeamPulse.Identity.Application.Abstractions;

/// <summary>
/// The sign-in throttle (FR-014, research R6): 5 failures for one email address from one client
/// address within 15 minutes lock that pair for 15 minutes. Keys come from
/// <see cref="Accounts.SignInThrottleKey"/>.
/// </summary>
public interface ISignInThrottle
{
    #region Public methods

    /// <summary>Whether the pair is locked now.</summary>
    /// <param name="key">The throttle key.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>True while the lock lasts.</returns>
    Task<bool> IsLockedAsync(string key, CancellationToken cancellationToken);

    /// <summary>Counts one failure; the fifth in a window sets the lock.</summary>
    /// <param name="key">The throttle key.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>A task that completes when the failure is counted.</returns>
    Task RecordFailureAsync(string key, CancellationToken cancellationToken);

    /// <summary>Forgets the pair's failures after a successful sign-in.</summary>
    /// <param name="key">The throttle key.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>A task that completes when the failures are forgotten.</returns>
    Task ClearAsync(string key, CancellationToken cancellationToken);

    #endregion
}
