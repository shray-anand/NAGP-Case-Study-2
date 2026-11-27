using System.Net;
using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Application.Accounts;
using TeamPulse.Identity.Infrastructure.Persistence;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// The sign-in throttle: 5 failures in 15 minutes lock one email and client address pair for 15
/// minutes (FR-014, data-model.md section 3, research R6).
/// </summary>
public sealed class ThrottleTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    #region Tests

    /// <summary>
    /// FR-014: five failures lock the email and client address pair, so a sixth attempt with the right
    /// password fails and is recorded as throttled.
    /// </summary>
    [Fact]
    public async Task Five_failures_lock_the_pair_and_the_sixth_attempt_is_throttled_even_with_the_right_password()
    {
        var user = await factory.SeedUserAsync();
        var client = factory.NewIPv4ClientAddress();

        await FailAsync(user.Email, client, times: 5);
        using var sixth = await factory.PostSignInAsync(user.Email, user.Password, client);

        Assert.Equal(HttpStatusCode.Unauthorized, sixth.StatusCode);
        var reasons = AuthFailures(user.Email, client).Select(e => (string?)e["reason"]).ToList();
        Assert.Equal(5, reasons.Count(r => r == AuthFailureReasons.InvalidCredentials));
        Assert.Equal(AuthFailureReasons.Throttled, reasons[^1]);
        Assert.Equal(6, reasons.Count);
        var row = await RowAsync(user.Email, client);
        Assert.Equal(5, row!.FailureCount);
        Assert.NotNull(row.LockedUntil);
    }

    /// <summary>FR-014: the lock applies to one pair only, so the same address signs in from another client address.</summary>
    [Fact]
    public async Task The_same_email_from_another_client_address_still_signs_in()
    {
        var user = await factory.SeedUserAsync();
        var locked = factory.NewClientAddress();
        await FailAsync(user.Email, locked, times: 5);

        await factory.SignInAsync(user.Email, user.Password, factory.NewClientAddress());
    }

    /// <summary>Research R6: attempts during a lock, right or wrong, don't change the failure count, the lock end or the window start.</summary>
    [Fact]
    public async Task Throttled_attempts_leave_the_row_unchanged()
    {
        var user = await factory.SeedUserAsync();
        var client = factory.NewClientAddress();
        await FailAsync(user.Email, client, times: 5);
        var before = await RowAsync(user.Email, client);

        await FailAsync(user.Email, client, times: 3);
        using var correct = await factory.PostSignInAsync(user.Email, user.Password, client);

        Assert.Equal(HttpStatusCode.Unauthorized, correct.StatusCode);
        var after = await RowAsync(user.Email, client);
        Assert.Equal(before!.FailureCount, after!.FailureCount);
        Assert.Equal(before.LockedUntil, after.LockedUntil);
        Assert.Equal(before.WindowStartedAt, after.WindowStartedAt);
    }

    /// <summary>Research R6: a successful sign-in before the lock clears the pair's failures by deleting its row.</summary>
    [Fact]
    public async Task A_successful_sign_in_deletes_the_row()
    {
        var user = await factory.SeedUserAsync();
        var client = factory.NewClientAddress();
        await FailAsync(user.Email, client, times: 2);
        Assert.NotNull(await RowAsync(user.Email, client));

        await factory.SignInAsync(user.Email, user.Password, client);

        Assert.Null(await RowAsync(user.Email, client));
    }

    /// <summary>FR-014: a failure after the 15-minute window has passed starts a new window instead of locking.</summary>
    [Fact]
    public async Task Failures_spread_over_more_than_15_minutes_do_not_lock()
    {
        var user = await factory.SeedUserAsync();
        var client = factory.NewClientAddress();
        await FailAsync(user.Email, client, times: 4);
        await AgeAsync(user.Email, client, TimeSpan.FromMinutes(16));

        await FailAsync(user.Email, client, times: 1);

        var row = await RowAsync(user.Email, client);
        Assert.Equal(1, row!.FailureCount);
        Assert.Null(row.LockedUntil);
        await factory.SignInAsync(user.Email, user.Password, client);
    }

    /// <summary>FR-014: once the lock's end time has passed, the right password signs in again.</summary>
    [Fact]
    public async Task The_lock_ends_when_locked_until_passes()
    {
        var user = await factory.SeedUserAsync();
        var client = factory.NewClientAddress();
        await FailAsync(user.Email, client, times: 5);

        await AgeAsync(user.Email, client, TimeSpan.FromMinutes(16));

        await factory.SignInAsync(user.Email, user.Password, client);
    }

    #endregion

    #region Private methods

    /// <summary>Makes <paramref name="times"/> sign-ins with a wrong password and asserts that each fails.</summary>
    private async Task FailAsync(string email, string client, int times)
    {
        for (var i = 0; i < times; i++)
        {
            using var response = await factory.PostSignInAsync(email, factory.NewPassword(), client);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    /// <summary>The auth-failure log events for the pair, matched by their opaque attempt key.</summary>
    private IEnumerable<BuildingBlocks.Testing.CapturedLog> AuthFailures(string email, string client)
    {
        var attemptKey = SignInThrottleKey.AttemptKey(Key(email, client));
        return factory.Logs.WithEvent(AuthFailureReasons.EventName).Where(e => Equals(e["attemptKey"], attemptKey));
    }

    /// <summary>The pair's stored throttle row, or null when there is none.</summary>
    private Task<SignInThrottleRow?> RowAsync(string email, string client)
    {
        var key = Key(email, client);
        return factory.WithDbAsync(db => db.SignInThrottles.AsNoTracking()
            .FirstOrDefaultAsync(t => t.ThrottleKey == key, TestContext.Current.CancellationToken));
    }

    /// <summary>Moves the window start, and any lock, <paramref name="by"/> into the past.</summary>
    private Task AgeAsync(string email, string client, TimeSpan by)
    {
        var key = Key(email, client);
        return factory.WithDbAsync(db => db.SignInThrottles.Where(t => t.ThrottleKey == key).ExecuteUpdateAsync(
            s => s.SetProperty(t => t.WindowStartedAt, t => t.WindowStartedAt - by)
                .SetProperty(t => t.LockedUntil, t => t.LockedUntil - by),
            TestContext.Current.CancellationToken));
    }

    /// <summary>The pair's throttle key, computed from the normalised address the way the service does.</summary>
    private static string Key(string email, string client) => SignInThrottleKey.Key(email.Trim().ToLowerInvariant(), client);

    #endregion
}
