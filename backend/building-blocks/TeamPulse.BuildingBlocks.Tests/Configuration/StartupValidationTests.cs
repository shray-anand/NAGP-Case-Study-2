using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Configuration;

/// <summary>Fail-fast configuration (data-model.md section 9 ConfigurationSetting, FR-021).</summary>
public sealed class StartupValidationTests
{
    #region Properties

    /// <summary>Each way to break the Auth settings, with the environment variable name the error must give.</summary>
    public static TheoryData<string, string> BrokenSettings => new()
    {
        { "missing_issuer", "Auth__Issuer" },
        { "missing_audience", "Auth__Audience" },
        { "missing_public_key", "Auth__PublicKeyPem" },
        { "empty_issuer", "Auth__Issuer" },
        { "not_a_pem", "Auth__PublicKeyPem" },
        { "ec_key", "Auth__PublicKeyPem" },
        { "rsa_1024", "Auth__PublicKeyPem" },
    };

    #endregion

    #region Tests

    /// <summary>
    /// A missing or invalid Auth setting stops startup with an error that names the setting and
    /// never contains any setting's value (FR-021).
    /// </summary>
    [Theory]
    [MemberData(nameof(BrokenSettings))]
    public async Task A_missing_or_invalid_auth_setting_fails_startup_naming_only_the_setting(string broken, string settingName)
    {
        var settings = new Dictionary<string, string?>(TestTokens.Instance.AuthSettings);
        Apply(broken, settings);
        await using var app = TeamPulseTestHost.Build(settings, configure: null, prefix: TeamPulseTestHost.Prefix, out var logs);

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains(settingName, error.Message, StringComparison.Ordinal);
        foreach (var value in settings.Values.Where(v => !string.IsNullOrEmpty(v)))
        {
            Assert.DoesNotContain(value!, error.Message, StringComparison.Ordinal);
        }

        logs.Dispose();
    }

    /// <summary>A worker with no public API validates no Auth settings, so it starts with none.</summary>
    [Fact]
    public async Task A_service_without_a_public_api_needs_no_auth_settings()
    {
        await using var app = TeamPulseTestHost.Build(new Dictionary<string, string?>(), configure: null, prefix: null, out var logs);

        await app.StartAsync(TestContext.Current.CancellationToken);
        await app.StopAsync(TestContext.Current.CancellationToken);

        logs.Dispose();
    }

    /// <summary>Any startup failure, not only invalid options, makes <c>RunTeamPulse</c> exit with code 1 (research R5).</summary>
    [Fact]
    public async Task A_hosted_service_that_fails_to_start_makes_RunTeamPulse_return_1()
    {
        // specs/002-identity research R5: any startup failure, not only invalid options, is exit 1.
        var app = TeamPulseTestHost.Build(
            settings: null,
            configure: builder => builder.Services.AddHostedService<FailingStartup>(),
            prefix: TeamPulseTestHost.Prefix,
            out var logs);

        var run = Task.Run(app.RunTeamPulse, TestContext.Current.CancellationToken);
        var exitCode = await run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        await app.DisposeAsync();
        logs.Dispose();
    }

    #endregion

    #region Private methods

    /// <summary>Breaks <paramref name="settings"/> in the way named by <paramref name="broken"/>, one of the <see cref="BrokenSettings"/> cases.</summary>
    private static void Apply(string broken, Dictionary<string, string?> settings)
    {
        switch (broken)
        {
            case "missing_issuer":
                settings.Remove("Auth:Issuer");
                break;
            case "missing_audience":
                settings.Remove("Auth:Audience");
                break;
            case "missing_public_key":
                settings.Remove("Auth:PublicKeyPem");
                break;
            case "empty_issuer":
                settings["Auth:Issuer"] = string.Empty;
                break;
            case "not_a_pem":
                settings["Auth:PublicKeyPem"] = "definitely-not-a-key";
                break;
            case "ec_key":
                using (var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256))
                {
                    settings["Auth:PublicKeyPem"] = ec.ExportSubjectPublicKeyInfoPem();
                }

                break;
            case "rsa_1024":
                using (var rsa = RSA.Create(1024))
                {
                    settings["Auth:PublicKeyPem"] = rsa.ExportSubjectPublicKeyInfoPem();
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(broken), broken, null);
        }
    }

    #endregion

    #region Nested types

    /// <summary>A hosted service that throws on start, standing in for an unreachable database.</summary>
    private sealed class FailingStartup : Microsoft.Extensions.Hosting.IHostedService
    {
        /// <summary>Fails the way a startup dependency check would.</summary>
        public Task StartAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The database is unreachable.");

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    #endregion
}
