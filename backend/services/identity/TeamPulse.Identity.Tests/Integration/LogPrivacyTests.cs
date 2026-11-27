using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TeamPulse.BuildingBlocks.Authentication;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// One full flow, then an explicit scan of every captured log entry for each value data-model.md
/// section 6 forbids (SC-007, FR-039), plus exactly one <c>auth_failed</c> per failed sign-in
/// (SC-008). Every other test class is covered by <see cref="IdentityFactory"/>'s scan on dispose.
/// </summary>
public sealed class LogPrivacyTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    #region Tests

    /// <summary>
    /// SC-007, FR-039, SC-008: a flow through team creation, registration, sign-ins, throttling and
    /// admin changes logs no email, name, password, token, hash or client address, and exactly one
    /// <c>auth_failed</c> per failed sign-in.
    /// </summary>
    [Fact]
    public async Task A_full_flow_logs_no_personal_or_secret_value_and_one_auth_failed_per_failure()
    {
        var forbidden = new List<string>();
        string Keep(string value)
        {
            forbidden.Add(value);
            return value;
        }

        var teamName = Keep(factory.NewTeamName("Privacy"));
        var email = Keep(factory.NewEmail("Privacy.Person"));
        var typedEmail = Keep($" {email.ToUpperInvariant()} ");
        var password = Keep(factory.NewPassword());
        var wrongPassword = Keep(factory.NewPassword());
        var displayName = Keep(factory.NewDisplayName("Priv"));
        var client = Keep(factory.NewIPv4ClientAddress());
        var lockedClient = Keep(factory.NewClientAddress());
        Keep(factory.AdminPassword);
        Keep(IdentityFactory.AdminEmail);

        var adminToken = await factory.AdminTokenAsync();
        using var admin = factory.CreateClient(adminToken);

        // Team creation.
        using var created = await admin.PostAsJsonAsync(new Uri("/api/identity/admin/teams", UriKind.Relative), new { name = teamName }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var teamId = (await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetString();

        // Registration.
        using var anonymous = factory.CreateClient();
        using var registered = await anonymous.PostAsJsonAsync(
            new Uri("/api/identity/registrations", UriKind.Relative),
            new { email = typedEmail, displayName, password, teamId },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registrationToken = (await registered.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("accessToken").GetString()!;
        var userId = (await factory.ReadUserByEmailAsync(email))!.Id;

        // Sign-in, a failure, and five more failures that lock one client address.
        var token = await factory.SignInAsync(typedEmail, password, client);
        var failures = 0;
        using (var failed = await factory.PostSignInAsync(email, wrongPassword, client))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
            failures++;
        }

        for (var i = 0; i < 5; i++)
        {
            using var failed = await factory.PostSignInAsync(email, wrongPassword, lockedClient);
            failures++;
        }

        using (var throttled = await factory.PostSignInAsync(email, password, lockedClient))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, throttled.StatusCode);
            failures++;
        }

        // Role and status changes.
        using var role = await admin.PutAsJsonAsync(
            new Uri($"/api/identity/admin/users/{userId}/role", UriKind.Relative), new { role = "manager", managedTeamId = teamId }, TestContext.Current.CancellationToken);
        using var status = await admin.PutAsJsonAsync(
            new Uri($"/api/identity/admin/users/{userId}/status", UriKind.Relative), new { status = "deactivated" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, role.StatusCode);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);

        foreach (var t in new[] { adminToken, registrationToken, token })
        {
            Keep(t);
            Keep(t[(t.LastIndexOf('.') + 1)..]);
        }

        Keep(email.ToLowerInvariant());
        Keep("AQAAAA");

        var entries = factory.Logs.Entries;
        Assert.NotEmpty(entries);
        var hits = entries
            .SelectMany(e => forbidden.Select(v => v.Trim()).Distinct().Where(v => e.AllText.Contains(v, StringComparison.OrdinalIgnoreCase)).Select(v => $"{e.Category}: {v}"))
            .ToList();
        Assert.Empty(hits);

        var authFailures = factory.Logs.WithEvent(AuthFailureReasons.EventName)
            .Where(e => e["reason"] is AuthFailureReasons.InvalidCredentials or AuthFailureReasons.Throttled)
            .ToList();
        Assert.Equal(failures, authFailures.Count);
        Assert.Equal(1, authFailures.Count(e => Equals(e["reason"], AuthFailureReasons.Throttled)));

        // The audit events are there, identified by opaque IDs only.
        Assert.Contains(factory.Logs.WithEvent("user_registered"), e => Equals(e["userId"], userId));
        Assert.Contains(factory.Logs.WithEvent("role_changed"), e => Equals(e["userId"], userId));
        Assert.Contains(factory.Logs.WithEvent("status_changed"), e => Equals(e["userId"], userId));
        Assert.NotEmpty(factory.Logs.WithEvent("team_created"));
        Assert.NotEmpty(factory.Logs.WithEvent("signed_in"));
    }

    #endregion
}
