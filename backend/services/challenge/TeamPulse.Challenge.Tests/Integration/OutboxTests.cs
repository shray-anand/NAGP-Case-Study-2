using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TeamPulse.Challenges.Application.Abstractions;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Enrollments;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// <c>ChallengeJoined</c> through the outbox (FR-006, FR-030, FR-033, data-model.md sections 3 and 14): it
/// commits with the enrollment, a failed save stores neither, and the published event matches its schema,
/// carries the join's fields and the request's correlation ID, and no name or description.
/// </summary>
public sealed class OutboxTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Tests

    /// <summary>The enrollment and its outbox row are stored together.</summary>
    [Fact]
    public async Task An_enrollment_and_its_event_are_stored_together()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin);

        using var join = await factory.JoinAsync(member, challenge.Id);

        Assert.Equal(HttpStatusCode.Created, join.StatusCode);
        var rows = await factory.WithDbAsync(db => db.OutboxMessages
            .Where(m => m.DetailType == "ChallengeJoined")
            .ToListAsync(TestContext.Current.CancellationToken));
        Assert.Single(rows, r => r.Detail.Contains(challenge.Id.ToString(), StringComparison.Ordinal));
    }

    /// <summary>A save the database refuses (the challenge is gone) stores neither the enrollment nor its event.</summary>
    [Fact]
    public async Task A_failed_save_stores_neither()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = Challenge.Create(
            ChallengeName.Create(factory.NewName()), null, ActivityType.Exercise, factory.Today, factory.Today.AddDays(9), 2,
            admin.UserId, factory.Today, factory.Clock.GetUtcNow());
        var before = await factory.WithDbAsync(db => db.OutboxMessages.CountAsync(TestContext.Current.CancellationToken));

        // The challenge is never saved, so the enrollment's foreign key refuses the insert.
        await using var scope = factory.Services.CreateAsyncScope();
        var enrollment = Enrollment.Join(challenge, member.UserId, member.TeamId, factory.Today, factory.Clock.GetUtcNow());
        scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
        await Assert.ThrowsAsync<MissingChallengeException>(() =>
            scope.ServiceProvider.GetRequiredService<IChallengeUnitOfWork>().SaveAsync(TestContext.Current.CancellationToken));

        Assert.Equal(before, await factory.WithDbAsync(db => db.OutboxMessages.CountAsync(TestContext.Current.CancellationToken)));
        Assert.False(await factory.WithDbAsync(db => db.Enrollments.AnyAsync(e => e.Id == enrollment.Id, TestContext.Current.CancellationToken)));
    }

    /// <summary>
    /// FR-006, FR-030, FR-033: the published <c>ChallengeJoined</c> matches its schema, carries every field
    /// of the join (the join date as <c>joinedOn</c>), the request's correlation ID, and no challenge text.
    /// </summary>
    [Fact]
    public async Task The_published_event_matches_its_contract()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin, startInDays: 1, days: 20, target: 4, activityType: "sleep");
        var correlationId = $"join-{Guid.NewGuid():N}";

        using var join = await factory.JoinAsync(member, challenge.Id, correlationId);
        var entries = await factory.Bus.WaitForAsync(
            all => all.Any(e => e.DetailType == "ChallengeJoined" && e.Detail.Contains(challenge.Id.ToString(), StringComparison.Ordinal)),
            TimeSpan.FromSeconds(10));

        var entry = entries.Single(e => e.DetailType == "ChallengeJoined" && e.Detail.Contains(challenge.Id.ToString(), StringComparison.Ordinal));
        var envelope = ChallengeFactory.AssertEventMatchesContract(entry);
        Assert.Equal("teampulse.challenge", entry.Source);
        Assert.Equal(correlationId, envelope.GetProperty("correlationId").GetString());
        var data = envelope.GetProperty("data");
        Assert.Equal(challenge.Id, data.GetProperty("challengeId").GetGuid());
        Assert.Equal(member.UserId, data.GetProperty("userId").GetGuid());
        Assert.Equal(member.TeamId, data.GetProperty("teamId").GetGuid());
        Assert.Equal("sleep", data.GetProperty("activityType").GetString());
        Assert.Equal(ChallengeFactory.Text(challenge.StartDate), data.GetProperty("startDate").GetString());
        Assert.Equal(ChallengeFactory.Text(challenge.EndDate), data.GetProperty("endDate").GetString());
        Assert.Equal(4, data.GetProperty("target").GetInt32());
        Assert.Equal(factory.DayText(0), data.GetProperty("joinedOn").GetString());
        Assert.DoesNotContain(challenge.Name, entry.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(challenge.Description!, entry.Detail, StringComparison.Ordinal);
    }

    #endregion
}
