using System.Text.Json;
using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>
/// FR-020, SC-006: another member's entries never appear, under any filter, for any role, including a
/// manager of the owner's team and an administrator.
/// </summary>
public sealed class EntryPrivacyTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Tests

    /// <summary>No filter, including the other member's own <c>habitId</c>, reveals their entries.</summary>
    /// <param name="role">The caller's role.</param>
    /// <param name="sameTeam">Whether the caller is in the owner's team (managers manage it either way).</param>
    [Theory]
    [InlineData("employee", true)]
    [InlineData("employee", false)]
    [InlineData("manager", false)]
    [InlineData("manager", true)]
    [InlineData("admin", false)]
    public async Task Another_members_entries_never_appear(string role, bool sameTeam)
    {
        var owner = TestMembers.Create(factory);
        var habit = Guid.NewGuid();
        await factory.WithDbAsync(async db =>
        {
            foreach (var offset in new[] { 0, -1, -2 })
            {
                var tracked = new TrackedHabit(habit, ActivityType.Exercise, IsActive: true, OwnedByCaller: true, factory.Clock.Start.AddDays(-30));
                var entry = ActivityEntry.Log(owner.UserId, owner.TeamId, tracked, factory.Today.AddDays(offset), EntryStatus.Done, factory.Clock.GetUtcNow());
                entry.ClearDomainEvents();
                db.ActivityEntries.Add(entry);
            }

            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        var caller = TestMembers.Create(factory, sameTeam ? owner.TeamId : null, role, managedTeamId: owner.TeamId);

        foreach (var query in new[] { string.Empty, $"habitId={habit}", "activityType=exercise", "status=done", $"habitId={habit}&status=done&activityType=exercise" })
        {
            using var response = await factory.SendAsync(caller, HttpMethod.Get, $"{TrackingFactory.EntriesPath}?{query}");
            var body = await TrackingFactory.AssertMatchesContract(response, "listEntries");
            Assert.Equal(0, body.GetProperty("total").GetInt32());
            Assert.Equal(JsonValueKind.Array, body.GetProperty("items").ValueKind);
            Assert.Empty(body.GetProperty("items").EnumerateArray());
        }
    }

    #endregion
}
