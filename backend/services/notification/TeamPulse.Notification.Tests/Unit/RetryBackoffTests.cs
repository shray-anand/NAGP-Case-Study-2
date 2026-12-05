using TeamPulse.Notification.Messaging;

namespace TeamPulse.Notification.Tests.Unit;

/// <summary>Research R3: a failed message waits <c>min(2 × 2^(receiveCount − 1), 60)</c> seconds.</summary>
public sealed class RetryBackoffTests
{
    #region Tests

    /// <summary>Research R3: about 2, 4, 8, 16 s, then capped at 60 s; a count below 1 counts as 1.</summary>
    /// <param name="receiveCount">The receive count.</param>
    /// <param name="seconds">The expected delay.</param>
    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 8)]
    [InlineData(4, 16)]
    [InlineData(5, 32)]
    [InlineData(6, 60)]
    [InlineData(40, 60)]
    [InlineData(int.MaxValue, 60)]
    public void Backoff_doubles_up_to_a_minute(int receiveCount, int seconds) =>
        Assert.Equal(seconds, RetryBackoff.SecondsFor(receiveCount));

    #endregion
}
