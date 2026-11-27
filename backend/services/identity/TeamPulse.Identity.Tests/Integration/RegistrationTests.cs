using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>Self-registration into an existing team (US3, FR-001 to FR-007).</summary>
public sealed class RegistrationTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    private static readonly Uri Registrations = new("/api/identity/registrations", UriKind.Relative);

    [Fact]
    public async Task A_visitor_registers_as_an_active_employee_and_is_signed_in()
    {
        var team = await factory.SeedTeamAsync();
        var email = factory.NewEmail("eve");
        var password = factory.NewPassword();
        var displayName = factory.NewDisplayName("Eve");

        using var response = await PostAsync(new { email, displayName, password, teamId = team.Id.ToString() });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/api/identity/me", response.Headers.Location?.OriginalString);
        var session = await IdentityFactory.AssertMatchesContract(response, "register");
        var token = new JsonWebToken(factory.RecordToken(session.GetProperty("accessToken").GetString()!));
        var user = (await factory.ReadUserByEmailAsync(email))!;
        Assert.Equal("employee", user.Role);
        Assert.Equal("active", user.Status);
        Assert.Equal(team.Id, user.TeamId);
        Assert.Null(user.ManagedTeamId);
        Assert.Equal(displayName, user.DisplayName);
        Assert.Equal(user.Id.ToString(), token.Subject);
        Assert.Equal("employee", token.GetClaim("role").Value);
        Assert.Equal(team.Id.ToString(), token.GetClaim("team_id").Value);
        var registered = Assert.Single(factory.Logs.WithEvent("user_registered"), e => Equals(e["userId"], user.Id));
        Assert.Equal(team.Id, registered["teamId"]);

        await factory.SignInAsync(email, password);
    }

    [Fact]
    public async Task An_email_already_in_use_in_another_case_is_a_conflict_that_reveals_nothing()
    {
        var team = await factory.SeedTeamAsync();
        var existing = await factory.SeedUserAsync();

        using var response = await PostAsync(new
        {
            email = $"  {existing.Email.ToUpperInvariant()} ",
            displayName = factory.NewDisplayName(),
            password = factory.NewPassword(),
            teamId = team.Id.ToString(),
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await IdentityFactory.AssertMatchesContract(response, "register");
        Assert.Equal("An account with this email address already exists.", problem.GetProperty("detail").GetString());
    }

    public static TheoryData<string, string> InvalidFields => new()
    {
        { "email", "not-an-email" },
        { "displayName", "   " },
        { "password", new string('p', 11) },
        { "password", new string('p', 129) },
        { "teamId", "x" },
        { "teamId", "unknown" },
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task Each_invalid_field_is_a_400_naming_it_and_nothing_is_stored(string field, string value)
    {
        var team = await factory.SeedTeamAsync();
        var email = factory.NewEmail();
        var body = new Dictionary<string, string>
        {
            ["email"] = email,
            ["displayName"] = factory.NewDisplayName(),
            ["password"] = factory.NewPassword(),
            ["teamId"] = team.Id.ToString(),
        };
        body[field] = value == "unknown" ? Guid.CreateVersion7().ToString() : value;
        if (field == "password")
        {
            factory.Sensitive(value);
        }

        using var response = await PostAsync(body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await IdentityFactory.AssertMatchesContract(response, "register");
        Assert.Equal([field], problem.GetProperty("errors").EnumerateObject().Select(p => p.Name));
        Assert.Equal(0, await factory.WithDbAsync(db => db.Users.CountAsync(u => u.Email == email, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task A_role_or_managed_team_in_the_body_is_ignored()
    {
        var team = await factory.SeedTeamAsync();
        var email = factory.NewEmail();

        using var response = await PostAsync(new
        {
            email,
            displayName = factory.NewDisplayName(),
            password = factory.NewPassword(),
            teamId = team.Id.ToString(),
            role = "admin",
            managedTeamId = team.Id.ToString(),
            status = "active",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var token = new JsonWebToken(factory.RecordToken(session.GetProperty("accessToken").GetString()!));
        Assert.Equal("employee", token.GetClaim("role").Value);
        Assert.False(token.TryGetClaim("managed_team_id", out _));
        var user = (await factory.ReadUserByEmailAsync(email))!;
        Assert.Equal("employee", user.Role);
        Assert.Null(user.ManagedTeamId);
    }

    private async Task<HttpResponseMessage> PostAsync(object body)
    {
        using var client = factory.CreateClient();
        return await client.PostAsJsonAsync(Registrations, body, TestContext.Current.CancellationToken);
    }
}
