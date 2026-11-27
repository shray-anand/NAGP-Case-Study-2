using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Authentication;

/// <summary>
/// The public <c>auth_failed</c> writer that Identity's sign-in uses (specs/002-identity research
/// R14, data-model.md section 6 <c>LogEvent</c>).
/// </summary>
public sealed class AuthFailureWriterTests
{
    [Theory]
    [InlineData(AuthFailureReasons.InvalidCredentials)]
    [InlineData(AuthFailureReasons.Throttled)]
    public void Write_logs_exactly_one_auth_failed_entry_with_the_reason(string reason)
    {
        using var logs = new CapturingLoggerProvider();

        AuthFailureLogging.Write(logs.CreateLogger("test"), reason);

        var entry = Assert.Single(logs.Entries);
        Assert.Equal(AuthFailureReasons.EventName, entry.EventId.Name);
        Assert.Equal(1001, entry.EventId.Id);
        Assert.Equal(reason, entry["reason"]);
        Assert.DoesNotContain(entry.State, p => p.Key == "attemptKey");
    }

    [Fact]
    public void Write_with_an_attempt_key_carries_it_unchanged()
    {
        using var logs = new CapturingLoggerProvider();
        // 16 hex characters, like a real attempt key, but plainly not a secret.
        var attemptKey = new string('a', 16);

        AuthFailureLogging.Write(logs.CreateLogger("test"), AuthFailureReasons.InvalidCredentials, attemptKey);

        var entry = Assert.Single(logs.WithEvent(AuthFailureReasons.EventName));
        Assert.Equal(AuthFailureReasons.InvalidCredentials, entry["reason"]);
        Assert.Equal(attemptKey, entry["attemptKey"]);
    }

    [Fact]
    public void The_sign_in_reasons_have_their_catalog_values()
    {
        Assert.Equal("invalid_credentials", AuthFailureReasons.InvalidCredentials);
        Assert.Equal("throttled", AuthFailureReasons.Throttled);
    }
}
