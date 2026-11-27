using System.Diagnostics;
using System.Net;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// Failures take about the same time whatever their cause (SC-006, FR-012): an unknown email
/// address still runs a hash, and so does a throttled attempt.
/// </summary>
[Collection(nameof(TimingCollection))]
public sealed class TimingTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    #region Constants and fields

    /// <summary>The number of timed sign-ins per failure cause; odd, so the median is one sample.</summary>
    private const int Samples = 21;

    /// <summary>The largest relative difference allowed between two medians.</summary>
    private const double Tolerance = 0.20;

    #endregion

    #region Tests

    /// <summary>
    /// SC-006, FR-012: the median times of unknown-email and throttled failures are within 20% of the
    /// wrong-password median.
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

        var unknown = new List<double>();
        var wrong = new List<double>();
        var throttled = new List<double>();
        for (var i = 0; i < Samples; i++)
        {
            unknown.Add(await TimeAsync(factory.NewEmail("nobody"), factory.NewPassword(), factory.NewClientAddress()));
            wrong.Add(await TimeAsync(user.Email, factory.NewPassword(), factory.NewClientAddress()));
            throttled.Add(await TimeAsync(user.Email, user.Password, lockedClient));
        }

        var wrongMedian = Median(wrong);
        var unknownMedian = Median(unknown);
        var throttledMedian = Median(throttled);
        // Shown with `dotnet test … --output Detailed`.
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Medians: wrong password {wrongMedian:F1} ms, unknown email {unknownMedian:F1} ms, throttled {throttledMedian:F1} ms");

        AssertWithin(unknownMedian, wrongMedian, "unknown email");
        AssertWithin(throttledMedian, wrongMedian, "throttled");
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

    /// <summary>Asserts that <paramref name="actual"/> is within <see cref="Tolerance"/> of <paramref name="reference"/>.</summary>
    private static void AssertWithin(double actual, double reference, string what)
    {
        var difference = Math.Abs(actual - reference) / reference;
        Assert.True(
            difference < Tolerance,
            $"The {what} median ({actual:F1} ms) differs from the wrong-password median ({reference:F1} ms) by {difference:P0}");
    }

    #endregion
}
