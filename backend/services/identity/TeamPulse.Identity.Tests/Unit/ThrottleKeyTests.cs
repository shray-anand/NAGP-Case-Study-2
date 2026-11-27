using System.Text.RegularExpressions;
using TeamPulse.Identity.Security;
using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Tests.Unit;

/// <summary>
/// The throttle key and the attempt key (data-model.md section 3 <c>SignInThrottle.throttle_key</c>,
/// section 6 <c>LogEvent.attemptKey</c>).
/// </summary>
public sealed partial class ThrottleKeyTests
{
    [Fact]
    public void The_key_is_64_lowercase_hex_characters()
    {
        Assert.Matches(LowerHex64(), SignInThrottle.Key("ana@corp.com", "203.0.113.7"));
    }

    [Fact]
    public void Two_spellings_of_one_address_from_one_client_give_the_same_key()
    {
        var a = SignInThrottle.Key(EmailAddress.Normalize(" Ana@Corp.COM "), "203.0.113.7");
        var b = SignInThrottle.Key(EmailAddress.Normalize("ana@corp.com"), "203.0.113.7");

        Assert.Equal(a, b);
    }

    [Fact]
    public void Another_client_address_gives_another_key()
    {
        Assert.NotEqual(
            SignInThrottle.Key("ana@corp.com", "203.0.113.7"),
            SignInThrottle.Key("ana@corp.com", "203.0.113.8"));
    }

    [Fact]
    public void The_key_reveals_neither_address()
    {
        var key = SignInThrottle.Key("ana@corp.com", "203.0.113.7");

        Assert.DoesNotContain("ana", key, StringComparison.Ordinal);
        Assert.DoesNotContain("203", key, StringComparison.Ordinal);
    }

    [Fact]
    public void The_attempt_key_is_the_first_16_characters_of_the_key()
    {
        var key = SignInThrottle.Key("ana@corp.com", "203.0.113.7");

        Assert.Equal(key[..16], SignInThrottle.AttemptKey(key));
        Assert.Matches("^[0-9a-f]{16}$", SignInThrottle.AttemptKey(key));
    }

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex LowerHex64();
}
