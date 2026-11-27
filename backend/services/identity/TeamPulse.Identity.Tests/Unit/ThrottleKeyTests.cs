using System.Text.RegularExpressions;
using TeamPulse.Identity.Application.Accounts;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Tests.Unit;

/// <summary>
/// The throttle key and the attempt key (data-model.md section 3 <c>SignInThrottle.throttle_key</c>,
/// section 6 <c>LogEvent.attemptKey</c>).
/// </summary>
public sealed partial class ThrottleKeyTests
{
    #region Tests

    /// <summary>The throttle key is a 64-character lower-case hex digest.</summary>
    [Fact]
    public void The_key_is_64_lowercase_hex_characters()
    {
        Assert.Matches(LowerHex64(), SignInThrottleKey.Key("ana@corp.com", "203.0.113.7"));
    }

    /// <summary>FR-014: the key is taken from the normalised address, so two spellings of it share one throttle.</summary>
    [Fact]
    public void Two_spellings_of_one_address_from_one_client_give_the_same_key()
    {
        var a = SignInThrottleKey.Key(EmailAddress.Normalize(" Ana@Corp.COM "), "203.0.113.7");
        var b = SignInThrottleKey.Key(EmailAddress.Normalize("ana@corp.com"), "203.0.113.7");

        Assert.Equal(a, b);
    }

    /// <summary>FR-014: the throttle is per email and client address pair, so another client address gets another key.</summary>
    [Fact]
    public void Another_client_address_gives_another_key()
    {
        Assert.NotEqual(
            SignInThrottleKey.Key("ana@corp.com", "203.0.113.7"),
            SignInThrottleKey.Key("ana@corp.com", "203.0.113.8"));
    }

    /// <summary>FR-039: the key contains neither the email address nor the client address.</summary>
    [Fact]
    public void The_key_reveals_neither_address()
    {
        var key = SignInThrottleKey.Key("ana@corp.com", "203.0.113.7");

        Assert.DoesNotContain("ana", key, StringComparison.Ordinal);
        Assert.DoesNotContain("203", key, StringComparison.Ordinal);
    }

    /// <summary>The attempt key in auth-failure logs is the throttle key's first 16 hex characters.</summary>
    [Fact]
    public void The_attempt_key_is_the_first_16_characters_of_the_key()
    {
        var key = SignInThrottleKey.Key("ana@corp.com", "203.0.113.7");

        Assert.Equal(key[..16], SignInThrottleKey.AttemptKey(key));
        Assert.Matches("^[0-9a-f]{16}$", SignInThrottleKey.AttemptKey(key));
    }

    #endregion

    #region Private methods

    /// <summary>Matches exactly 64 lower-case hex characters.</summary>
    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex LowerHex64();

    #endregion
}
