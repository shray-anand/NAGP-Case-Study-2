using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.BuildingBlocks.Security;
using TeamPulse.Identity.Application.Accounts;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>Sign-in (FR-008 to FR-015, US1-1 to US1-4, SC-008).</summary>
public sealed class SignInTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    #region Tests

    /// <summary>
    /// FR-009, FR-015, US1-1: the initial administrator gets an RS256 session with the subject, role,
    /// team, issuer and audience claims, a one-hour lifetime and a matching <c>expiresAt</c>.
    /// </summary>
    [Fact]
    public async Task The_initial_administrator_signs_in_and_gets_a_session_with_the_right_claims()
    {
        using var response = await factory.PostSignInAsync(IdentityFactory.AdminEmail, factory.AdminPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await IdentityFactory.AssertMatchesContract(response, "signIn");
        var token = new JsonWebToken(factory.RecordToken(body.GetProperty("accessToken").GetString()!));
        var admin = (await factory.ReadUserByEmailAsync(IdentityFactory.AdminEmail))!;

        Assert.Equal("RS256", token.Alg);
        Assert.Equal(admin.Id.ToString(), token.Subject);
        Assert.Equal("admin", token.GetClaim("role").Value);
        Assert.Equal(admin.TeamId.ToString(), token.GetClaim("team_id").Value);
        Assert.False(token.TryGetClaim("managed_team_id", out _));
        Assert.Equal(TestTokens.Issuer, token.Issuer);
        Assert.Equal([TestTokens.Audience], token.Audiences);
        var iat = Seconds(token, "iat");
        Assert.Equal(iat, Seconds(token, "nbf"));
        Assert.Equal(iat + 3600, Seconds(token, "exp"));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(Seconds(token, "exp")), body.GetProperty("expiresAt").GetDateTimeOffset());
        Assert.Equal("Bearer", body.GetProperty("tokenType").GetString());
        // Other tests in this class sign the administrator in on the same host, so count only this
        // request's entries.
        var correlationId = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.Single(
            factory.Logs.WithEvent("signed_in"),
            e => Equals(e["userId"], admin.Id) && Equals(e["correlationId"], correlationId));
    }

    /// <summary>FR-003, FR-008: sign-in matches the email address ignoring letter case and surrounding spaces.</summary>
    [Fact]
    public async Task The_email_is_compared_ignoring_case_and_surrounding_spaces()
    {
        using var response = await factory.PostSignInAsync(" Admin@TeamPulse.local ", factory.AdminPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        factory.RecordToken((await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("accessToken").GetString()!);
    }

    /// <summary>FR-009: a manager's session carries the managed team as well as the home team.</summary>
    [Fact]
    public async Task A_manager_session_carries_the_managed_team()
    {
        var managed = await factory.SeedTeamAsync();
        var manager = await factory.SeedUserAsync(role: "manager", managedTeamId: managed.Id);

        var token = new JsonWebToken(await factory.SignInAsync(manager.Email, manager.Password));

        Assert.Equal("manager", token.GetClaim("role").Value);
        Assert.Equal(managed.Id.ToString(), token.GetClaim("managed_team_id").Value);
        Assert.Equal(manager.TeamId.ToString(), token.GetClaim("team_id").Value);
    }

    /// <summary>
    /// FR-012, FR-013, SC-008: an unknown address, a wrong password and a deactivated account get the
    /// same 401 problem, and each records exactly one generic auth failure.
    /// </summary>
    [Fact]
    public async Task Unknown_email_wrong_password_and_deactivated_account_get_identical_failures()
    {
        var active = await factory.SeedUserAsync();
        var deactivated = await factory.SeedUserAsync(status: "deactivated");
        var attempts = new (string Email, string Password)[]
        {
            (factory.NewEmail("nobody"), factory.NewPassword()),
            (active.Email, factory.NewPassword()),
            (deactivated.Email, deactivated.Password),
        };

        var bodies = new List<JsonElement>();
        foreach (var (email, password) in attempts)
        {
            var client = factory.NewClientAddress();
            using var response = await factory.PostSignInAsync(email, password, client);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            bodies.Add(await IdentityFactory.AssertMatchesContract(response, "signIn"));

            // SC-008: exactly one auth_failed per failure, with the generic reason.
            var failure = Assert.Single(AuthFailures(email, client));
            Assert.Equal(AuthFailureReasons.InvalidCredentials, failure["reason"]);
        }

        foreach (var field in new[] { "type", "title", "status", "detail" })
        {
            Assert.Single(bodies.Select(b => b.GetProperty(field).ToString()).Distinct());
        }

        Assert.Equal(
            "The email address or password is incorrect, or sign-in is temporarily blocked. Try again later.",
            bodies[0].GetProperty("detail").GetString());
    }

    /// <summary>
    /// A malformed sign-in request is a 400 naming the bad fields, and records neither an auth failure
    /// nor a throttle row.
    /// </summary>
    [Theory]
    [InlineData("missing_email")]
    [InlineData("missing_password")]
    [InlineData("password_1025")]
    [InlineData("empty_body")]
    public async Task An_invalid_request_is_a_400_with_field_errors_and_not_a_failed_sign_in(string variant)
    {
        var user = await factory.SeedUserAsync();
        var client = factory.NewClientAddress();
        object body = variant switch
        {
            "missing_email" => new { password = user.Password },
            "missing_password" => new { email = user.Email },
            "password_1025" => new { email = user.Email, password = new string('p', 1025) },
            _ => new { },
        };
        var expectedFields = variant switch
        {
            "missing_email" => new[] { "email" },
            "empty_body" => ["email", "password"],
            _ => ["password"],
        };

        using var http = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(IdentityFactory.SignInPath, UriKind.Relative))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", client);
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await IdentityFactory.AssertMatchesContract(response, "signIn");
        Assert.Equal(expectedFields, problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Empty(AuthFailures(user.Email, client));
        Assert.Equal(0, await ThrottleRowsAsync(user.Email, client));
    }

    /// <summary>FR-006: a hash made with fewer iterations than configured is rehashed after a successful sign-in.</summary>
    [Fact]
    public async Task A_hash_with_fewer_iterations_is_replaced_after_a_successful_sign_in()
    {
        var user = await factory.SeedUserAsync();
        var weak = new PasswordHasher<object>(Options.Create(new PasswordHasherOptions { IterationCount = 10_000 }))
            .HashPassword(new object(), user.Password);
        await factory.WithDbAsync(db => db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, weak), TestContext.Current.CancellationToken));

        await factory.SignInAsync(user.Email, user.Password);

        var stored = (await factory.ReadUserAsync(user.Id))!.PasswordHash;
        Assert.NotEqual(weak, stored);
        Assert.Equal(PasswordCheck.Succeeded, new PasswordHashing().Verify(stored, user.Password));
    }

    #endregion

    #region Private methods

    /// <summary>The auth-failure log events for <paramref name="email"/> from <paramref name="clientAddress"/>, matched by their opaque attempt key.</summary>
    private IEnumerable<CapturedLog> AuthFailures(string email, string clientAddress)
    {
        var attemptKey = SignInThrottleKey.AttemptKey(SignInThrottleKey.Key(email.Trim().ToLowerInvariant(), clientAddress));
        return factory.Logs.WithEvent(AuthFailureReasons.EventName).Where(e => Equals(e["attemptKey"], attemptKey));
    }

    /// <summary>The number of throttle rows stored for <paramref name="email"/> from <paramref name="clientAddress"/>.</summary>
    private Task<int> ThrottleRowsAsync(string email, string clientAddress)
    {
        var key = SignInThrottleKey.Key(email.Trim().ToLowerInvariant(), clientAddress);
        return factory.WithDbAsync(db => db.SignInThrottles.CountAsync(t => t.ThrottleKey == key, TestContext.Current.CancellationToken));
    }

    /// <summary>The Unix-seconds value of the numeric date claim <paramref name="claim"/>.</summary>
    private static long Seconds(JsonWebToken token, string claim) =>
        long.Parse(token.GetClaim(claim).Value, CultureInfo.InvariantCulture);

    #endregion
}
