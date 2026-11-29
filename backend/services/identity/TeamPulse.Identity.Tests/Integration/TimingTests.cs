using System.Diagnostics;
using System.Net;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// Failures take about the same time whatever their cause (SC-006, FR-012): an unknown email
/// address still runs a hash, and so does a throttled attempt.
/// </summary>
[Collection(nameof(TimingCollection))]
[Trait("Category", "Timing")]
public sealed class TimingTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    #region Constants and fields

    /// <summary>The number of timed sign-ins per failure cause; odd, so the median is one sample.</summary>
    private const int Samples = 21;

    /// <summary>The largest relative difference allowed between a cause's time and the wrong-password time.</summary>
    private const double Tolerance = 0.20;

    #endregion

    #region Tests

    /// <summary>
    /// SC-006, FR-012: unknown-email and throttled failures take within 20% of the time of a wrong
    /// password. Each round times the three causes back to back, in a rotating order, and the test
    /// compares the median of the per-round ratios. Requests in one round see the same machine load,
    /// so other test processes sharing the CPU don't skew one cause more than another.
    /// </summary>
    [Fact]
    public async Task Unknown_email_wrong_password_and_throttled_failures_take_similar_time()
    {
        var user = await factory.SeedUserAsync();
        var lockedClient = factory.NewClientAddress();
        for (var i = 0; i < 5; i++)
        {
            await TimeAsync(user.Email, factory.NewPassword(), lockedClient);
        }

        // Warm up both paths so JIT and connection pooling don't land in the first samples.
        for (var i = 0; i < 3; i++)
        {
            await TimeAsync(factory.NewEmail("warmup"), factory.NewPassword(), factory.NewClientAddress());
            await TimeAsync(user.Email, factory.NewPassword(), factory.NewClientAddress());
        }

        var unknownRatios = new List<double>();
        var throttledRatios = new List<double>();
        var wrongTimes = new List<double>();
        var attempts = new Func<Task<double>>[]
        {
            () => TimeAsync(factory.NewEmail("nobody"), factory.NewPassword(), factory.NewClientAddress()),
            () => TimeAsync(user.Email, factory.NewPassword(), factory.NewClientAddress()),
            () => TimeAsync(user.Email, user.Password, lockedClient),
        };
        for (var i = 0; i < Samples; i++)
        {
            var times = new double[attempts.Length];
            for (var j = 0; j < attempts.Length; j++)
            {
                var cause = (i + j) % attempts.Length;
                times[cause] = await attempts[cause]();
            }

            wrongTimes.Add(times[1]);
            unknownRatios.Add(times[0] / times[1]);
            throttledRatios.Add(times[2] / times[1]);
        }

        var unknownRatio = Median(unknownRatios);
        var throttledRatio = Median(throttledRatios);
        // Shown with `dotnet test … --output Detailed`.
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Wrong password median {Median(wrongTimes):F1} ms; unknown email ×{unknownRatio:F2}, throttled ×{throttledRatio:F2}");

        AssertWithin(unknownRatio, "unknown email");
        AssertWithin(throttledRatio, "throttled");
    }

    #endregion

    #region Private methods

    /// <summary>Times one sign-in, in milliseconds, and asserts that it failed with 401.</summary>
    private async Task<double> TimeAsync(string email, string password, string client)
    {
        var started = Stopwatch.GetTimestamp();
        using var response = await factory.PostSignInAsync(email, password, client);
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        return elapsed;
    }

    /// <summary>The median of <paramref name="values"/>, which resists outliers from GC pauses.</summary>
    private static double Median(List<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted[sorted.Count / 2];
    }

    /// <summary>Asserts that a median time ratio to the wrong-password time is within <see cref="Tolerance"/> of 1.</summary>
    private static void AssertWithin(double ratio, string what)
    {
        var difference = Math.Abs(ratio - 1);
        Assert.True(
            difference < Tolerance,
            $"The {what} failure takes {ratio:F2}× the wrong-password time, a difference of {difference:P0}");
    }

    #endregion
}
