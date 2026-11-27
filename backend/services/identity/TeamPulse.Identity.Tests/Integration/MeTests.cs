using System.Net;
using TeamPulse.BuildingBlocks.Authentication;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>The caller's own account (FR-026, US1-3).</summary>
public sealed class MeTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    #region Constants and fields

    /// <summary>The own-account route.</summary>
    private static readonly Uri Me = new("/api/identity/me", UriKind.Relative);

    #endregion

    #region Tests

    /// <summary>FR-026, US1-3: an employee reads their own account, including their team's name and no managed team.</summary>
    [Fact]
    public async Task An_employee_gets_their_own_account_with_the_team_name()
    {
        var team = await factory.SeedTeamAsync();
        var user = await factory.SeedUserAsync(teamId: team.Id);
        using var client = factory.CreateClient(await factory.SignInAsync(user.Email, user.Password));

        using var response = await client.GetAsync(Me, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var account = await IdentityFactory.AssertMatchesContract(response, "getMe");
        Assert.Equal(user.Id, account.GetProperty("id").GetGuid());
        Assert.Equal(user.Email, account.GetProperty("email").GetString());
        Assert.Equal(user.DisplayName, account.GetProperty("displayName").GetString());
        Assert.Equal("employee", account.GetProperty("role").GetString());
        Assert.Equal(team.Id, account.GetProperty("team").GetProperty("id").GetGuid());
        Assert.Equal(team.Name, account.GetProperty("team").GetProperty("name").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, account.GetProperty("managedTeam").ValueKind);
    }

    /// <summary>A request with no token gets the contract's 401 and records exactly one missing-token auth-failure event.</summary>
    [Fact]
    public async Task Without_a_token_the_response_is_401_with_one_missing_token_event()
    {
        var before = MissingTokenEvents();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(Me, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await IdentityFactory.AssertMatchesContract(response, "getMe");
        Assert.Equal(before + 1, MissingTokenEvents());
    }

    #endregion

    #region Private methods

    /// <summary>The number of auth-failure log events so far with the missing-token reason.</summary>
    private int MissingTokenEvents() =>
        factory.Logs.WithEvent(AuthFailureReasons.EventName).Count(e => Equals(e["reason"], AuthFailureReasons.MissingToken));

    #endregion
}
