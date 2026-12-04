namespace TeamPulse.Notification.Messaging;

/// <summary>
/// The visibility a failed message gets before its next receive: <c>min(2 s × 2^(receiveCount − 1), 60 s)</c>,
/// so retries come at about 2, 4, 8 and 16 s and redrive after 5 receives takes about 30 s (research R3).
/// </summary>
public static class RetryBackoff
{
    #region Constants and fields

    /// <summary>The first retry's delay.</summary>
    public const int BaseSeconds = 2;

    /// <summary>The longest delay.</summary>
    public const int MaxSeconds = 60;

    #endregion

    #region Public methods

    /// <summary>The delay before the next receive, in seconds.</summary>
    /// <param name="receiveCount">How many times the queue has delivered the message, from 1; lower values count as 1.</param>
    /// <returns>The delay.</returns>
    public static int SecondsFor(int receiveCount)
    {
        var exponent = Math.Max(receiveCount, 1) - 1;
        return exponent >= 5 ? MaxSeconds : Math.Min(BaseSeconds << exponent, MaxSeconds);
    }

    #endregion
}
