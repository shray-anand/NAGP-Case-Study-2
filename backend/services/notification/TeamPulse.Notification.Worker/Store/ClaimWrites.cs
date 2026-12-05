using TeamPulse.BuildingBlocks.DynamoDb;

namespace TeamPulse.Notification.Store;

/// <summary>
/// Retries a claim write that the store didn't answer in time (research R7). Such a write may still
/// have landed: the retry carries the same claim token, and the claim conditions accept their own
/// token, so a landed write is recognised as this copy's own instead of holding it out until its
/// lease runs out. Every other copy has a different token, so exactly-once delivery is unchanged.
/// </summary>
internal static class ClaimWrites
{
    #region Constants and fields

    /// <summary>How many times one claim write is tried before the failure reaches the consumer's retry.</summary>
    public const int Attempts = 3;

    #endregion

    #region Public methods

    /// <summary>Runs a claim write, retrying it while the store is unavailable, up to <see cref="Attempts"/> times.</summary>
    /// <typeparam name="T">The write's result.</typeparam>
    /// <param name="write">The write, given its attempt number from 1.</param>
    /// <returns>The write's result.</returns>
    /// <exception cref="DynamoStoreUnavailableException">The store was unavailable on every attempt.</exception>
    public static async Task<T> RetryAsync<T>(Func<int, Task<T>> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await write(attempt);
            }
            catch (DynamoStoreUnavailableException) when (attempt < Attempts)
            {
                // The write may have landed: the next attempt, with the same token, finds out.
            }
        }
    }

    #endregion
}
