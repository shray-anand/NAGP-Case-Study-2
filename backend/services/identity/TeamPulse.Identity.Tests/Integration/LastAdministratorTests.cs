using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Tests.Integration;

/// <summary>
/// The platform always keeps an active administrator (FR-023, research R8). Each test gets its own
/// database, because these tests change the initial administrator.
/// </summary>
public sealed class LastAdministratorTests(PostgresContainerFixture postgres)
{
    #region Constants and fields

    /// <summary>The problem detail the contract gives for a change that would remove the last active administrator.</summary>
    private const string LastAdminDetail = "The platform must keep at least one active administrator.";

    #endregion

    #region Tests

    /// <summary>FR-023: demoting or deactivating the only active administrator is a 409 and leaves the account unchanged.</summary>
    [Fact]
    public async Task The_only_active_administrator_cannot_be_demoted_or_deactivated()
    {
        await using var factory = new IdentityFactory(postgres);
        await factory.InitializeAsync();
        var adminId = (await factory.ReadUserByEmailAsync(IdentityFactory.AdminEmail))!.Id;
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        using var demote = await admin.PutAsJsonAsync(Path(adminId, "role"), new { role = "employee" }, TestContext.Current.CancellationToken);
        using var deactivate = await admin.PutAsJsonAsync(Path(adminId, "status"), new { status = "deactivated" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, demote.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, deactivate.StatusCode);
        Assert.Equal(LastAdminDetail, (await IdentityFactory.AssertMatchesContract(demote, "adminSetRole")).GetProperty("detail").GetString());
        Assert.Equal(LastAdminDetail, (await IdentityFactory.AssertMatchesContract(deactivate, "adminSetStatus")).GetProperty("detail").GetString());
        var stored = (await factory.ReadUserAsync(adminId))!;
        Assert.Equal(("admin", "active"), (stored.Role, stored.Status));
    }

    /// <summary>FR-023: an administrator may demote themselves while another active administrator remains.</summary>
    [Fact]
    public async Task An_administrator_may_step_down_when_another_active_one_remains()
    {
        await using var factory = new IdentityFactory(postgres);
        await factory.InitializeAsync();
        await factory.SeedUserAsync(role: "admin");
        var adminId = (await factory.ReadUserByEmailAsync(IdentityFactory.AdminEmail))!.Id;
        using var admin = factory.CreateClient(await factory.AdminTokenAsync());

        using var response = await admin.PutAsJsonAsync(Path(adminId, "role"), new { role = "employee" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// FR-023, research R8: when the only two administrators demote each other at the same time, one
    /// change succeeds, the other is a 409, and one active administrator remains.
    /// </summary>
    [Fact]
    public async Task Two_administrators_demoting_each_other_at_once_leave_one_active_administrator()
    {
        await using var factory = new IdentityFactory(postgres);
        await factory.InitializeAsync();
        var initial = (await factory.ReadUserByEmailAsync(IdentityFactory.AdminEmail))!.Id;
        var second = await factory.SeedUserAsync(role: "admin");
        using var asInitial = factory.CreateClient(await factory.AdminTokenAsync());
        using var asSecond = factory.CreateClient(await factory.SignInAsync(second.Email, second.Password));

        var responses = await Task.WhenAll(
            asInitial.PutAsJsonAsync(Path(second.Id, "role"), new { role = "employee" }, TestContext.Current.CancellationToken),
            asSecond.PutAsJsonAsync(Path(initial, "role"), new { role = "employee" }, TestContext.Current.CancellationToken));

        try
        {
            Assert.Equal(
                [HttpStatusCode.OK, HttpStatusCode.Conflict],
                responses.Select(r => r.StatusCode).Order());
            var activeAdmins = await factory.WithDbAsync(db =>
                db.Users.CountAsync(u => u.Role == UserRole.Admin && u.Status == AccountStatus.Active, TestContext.Current.CancellationToken));
            Assert.Equal(1, activeAdmins);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    #endregion

    #region Private methods

    /// <summary>The admin route for <paramref name="operation"/> (<c>role</c> or <c>status</c>) on <paramref name="userId"/>.</summary>
    private static Uri Path(Guid userId, string operation) => new($"/api/identity/admin/users/{userId}/{operation}", UriKind.Relative);

    #endregion
}
