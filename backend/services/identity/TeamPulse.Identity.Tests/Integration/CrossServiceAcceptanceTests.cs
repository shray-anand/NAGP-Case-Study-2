using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Tokens;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// A session issued by Identity is accepted by another service that has only the public key, with
/// Identity stopped (SC-004, research R13). Every other service validates through the same
/// BuildingBlocks setup this host uses.
/// </summary>
public sealed class CrossServiceAcceptanceTests(PostgresContainerFixture postgres)
{
    #region Constants and fields

    /// <summary>The test host's route that echoes the caller context it built from the token.</summary>
    private const string WhoAmI = TeamPulseTestHost.Prefix + "/whoami";

    #endregion

    #region Tests

    /// <summary>
    /// SC-004: with Identity stopped, a host holding only the public key accepts administrator and
    /// manager sessions with the right caller context, and refuses a session edited to claim another role.
    /// </summary>
    [Fact]
    public async Task Identity_sessions_are_accepted_by_a_service_with_only_the_public_key()
    {
        string adminToken;
        string managerToken;
        SeededUser manager;
        Guid adminId;
        Guid adminTeamId;
        await using (var identity = new IdentityFactory(postgres))
        {
            await identity.InitializeAsync();
            adminToken = await identity.AdminTokenAsync();
            var managed = await identity.SeedTeamAsync();
            manager = await identity.SeedUserAsync(role: Roles.Manager, managedTeamId: managed.Id);
            managerToken = await identity.SignInAsync(manager.Email, manager.Password);
            var admin = (await identity.ReadUserByEmailAsync(IdentityFactory.AdminEmail))!;
            adminId = admin.Id;
            adminTeamId = admin.TeamId;
        }

        // Identity is stopped. This host knows only the issuer, audience and public key.
        await using var other = await TeamPulseTestHost.StartAsync(
            api => api.MapGet("/whoami", (CallerContext caller) => Results.Ok(caller)),
            settings: TestTokens.Instance.AuthSettings);

        using (var response = await other.GetAsync(WhoAmI, adminToken))
        {
            other.AssertAccepted(response);
            Assert.Equal(
                new CallerContext(adminId.ToString(), Roles.Admin, adminTeamId.ToString(), null),
                await response.Content.ReadFromJsonAsync<CallerContext>(TestContext.Current.CancellationToken));
        }

        using (var response = await other.GetAsync(WhoAmI, managerToken))
        {
            other.AssertAccepted(response);
            Assert.Equal(
                new CallerContext(manager.Id.ToString(), Roles.Manager, manager.TeamId.ToString(), manager.ManagedTeamId!.Value.ToString()),
                await response.Content.ReadFromJsonAsync<CallerContext>(TestContext.Current.CancellationToken));
        }

        // Spec edge case: a session edited to claim another role keeps its old signature, so it
        // fails validation.
        using (var response = await other.GetAsync(WhoAmI, WithRole(managerToken, Roles.Admin)))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    #endregion

    #region Private methods

    /// <summary><paramref name="token"/> with its payload's role claim replaced and its original signature kept.</summary>
    private static string WithRole(string token, string role)
    {
        var parts = token.Split('.');
        var payload = JsonNode.Parse(Base64UrlEncoder.Decode(parts[1]))!.AsObject();
        payload["role"] = role;
        parts[1] = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(payload.ToJsonString()));
        return string.Join('.', parts);
    }

    #endregion
}
