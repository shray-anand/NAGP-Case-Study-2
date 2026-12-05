using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// The milestone record protocol of data-model.md section 5 (research R8): announced once, highest
/// only, a live claim retryable, a sink failure released back to the previous <c>highest</c>.
/// </summary>
/// <param name="factory">The worker.</param>
public sealed class MilestoneRecordTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Tests

    /// <summary>Research R8: a first milestone claims; equal and lower ones later don't; a higher one supersedes.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Only_a_higher_milestone_claims_again()
    {
        var records = factory.Get<MilestoneRecords>();
        var key = MilestoneRecords.StreakKey(Guid.NewGuid());
        var cancel = TestContext.Current.CancellationToken;

        var first = await records.ClaimAsync(key, 7, cancel);
        Assert.Equal(ClaimStatus.Claimed, first.Status);
        Assert.True(await records.ConfirmAsync(key, first.Token!, cancel));

        Assert.Equal(ClaimStatus.AlreadyDelivered, (await records.ClaimAsync(key, 7, cancel)).Status);
        Assert.Equal(ClaimStatus.AlreadyDelivered, (await records.ClaimAsync(key, 3, cancel)).Status);
        var higher = await records.ClaimAsync(key, 30, cancel);
        Assert.Equal(ClaimStatus.Claimed, higher.Status);
        Assert.True(await records.ConfirmAsync(key, higher.Token!, cancel));

        var item = await records.ReadAsync(key, cancel);
        Assert.Equal("30", item!["highest"].N);
        Assert.False(item.ContainsKey("pending"));
        Assert.False(item.ContainsKey("claimToken"));
        Assert.False(item.ContainsKey("leaseUntil"));
    }

    /// <summary>Research R8: the same milestone under a live claim is held (retryable); after the lease it can be taken over.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_live_claim_is_held_until_its_lease_runs_out()
    {
        var records = factory.Get<MilestoneRecords>();
        var key = MilestoneRecords.TeamKey(Guid.NewGuid(), Guid.NewGuid());
        var cancel = TestContext.Current.CancellationToken;

        var crashed = await records.ClaimAsync(key, 50, cancel);
        Assert.Equal(ClaimStatus.Claimed, crashed.Status);
        Assert.Equal(ClaimStatus.Held, (await records.ClaimAsync(key, 50, cancel)).Status);
        Assert.Equal(ClaimStatus.AlreadyDelivered, (await records.ClaimAsync(key, 25, cancel)).Status);

        factory.Clock.Advance(TimeSpan.FromSeconds(31));
        var retaken = await records.ClaimAsync(key, 50, cancel);
        Assert.Equal(ClaimStatus.Claimed, retaken.Status);
        Assert.False(await records.ConfirmAsync(key, crashed.Token!, cancel));
        Assert.True(await records.ConfirmAsync(key, retaken.Token!, cancel));
    }

    /// <summary>Data-model.md section 5: a release returns <c>highest</c> to the previous milestone, or to 0 when there was none.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_release_returns_to_the_previous_highest()
    {
        var records = factory.Get<MilestoneRecords>();
        var key = MilestoneRecords.StreakKey(Guid.NewGuid());
        var cancel = TestContext.Current.CancellationToken;

        var none = await records.ClaimAsync(key, 3, cancel);
        await records.ReleaseAsync(key, none.Token!, cancel);
        Assert.Equal("0", (await records.ReadAsync(key, cancel))!["highest"].N);

        var three = await records.ClaimAsync(key, 3, cancel);
        Assert.Equal(ClaimStatus.Claimed, three.Status);
        Assert.True(await records.ConfirmAsync(key, three.Token!, cancel));
        var seven = await records.ClaimAsync(key, 7, cancel);
        await records.ReleaseAsync(key, seven.Token!, cancel);

        var item = await records.ReadAsync(key, cancel);
        Assert.Equal("3", item!["highest"].N);
        Assert.False(item.ContainsKey("pending"));
        Assert.Equal(ClaimStatus.Claimed, (await records.ClaimAsync(key, 7, cancel)).Status);
    }

    /// <summary>Research R7, R8: a sink failure while announcing releases the claim, and the retry announces the milestone once.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_sink_failure_is_retried_without_losing_the_milestone()
    {
        factory.Start();
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();
        await factory.SendAllAndDrainAsync(TestEvent.StreakUpdated(user, habit, 3));

        factory.Sink.FailWhen = entry => entry.UserId == user && entry.NotificationId.EndsWith(":7", StringComparison.Ordinal);
        var failing = await factory.SendAsync(TestEvent.StreakUpdated(user, habit, 7));
        await NotificationWorkerFactory.WaitForAsync(
            () => factory.Logs.WithEvent("event_processing_failed").Any(l => Equals(l["eventId"], failing)), what: "the sink failure");
        factory.Sink.FailWhen = null;
        await factory.WaitUntilDrainedAsync();

        Assert.Equal(
            [3, 7],
            factory.Sink.For("streak-milestone", user).Select(e => e.Document.GetProperty("details").GetProperty("milestone").GetInt32()));
        Assert.Equal(["applied"], factory.OutcomesOf(failing));
    }

    /// <summary>FR-009: concurrent copies of one milestone write one entry.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Concurrent_copies_write_one_entry()
    {
        factory.Start();
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();
        factory.Sink.WriteDelay = TimeSpan.FromMilliseconds(300);
        try
        {
            var ids = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => factory.SendAsync(TestEvent.StreakUpdated(user, habit, 14))));
            await factory.WaitUntilDrainedAsync();

            Assert.Single(factory.Sink.For("streak-milestone", user));
            var outcomes = ids.Select(id => factory.OutcomesOf(id).Single()).ToList();
            Assert.Equal(1, outcomes.Count(o => o == "applied"));
            Assert.Equal(4, outcomes.Count(o => o == "duplicate"));
        }
        finally
        {
            factory.Sink.WriteDelay = TimeSpan.Zero;
        }
    }

    /// <summary>
    /// Research R8: a claim that lands after the store's timeout is retried with the same token and
    /// kept, with the previous highest it recorded, instead of being held by its own lease.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_claim_that_lands_but_times_out_is_kept_by_its_retry()
    {
        var key = MilestoneRecords.StreakKey(Guid.NewGuid());
        var cancel = TestContext.Current.CancellationToken;
        using var store = FlakyStore(1);

        var claim = await new MilestoneRecords(store, factory.Clock).ClaimAsync(key, 7, cancel);

        Assert.Equal(ClaimStatus.Claimed, claim.Status);
        var item = await factory.Get<MilestoneRecords>().ReadAsync(key, cancel);
        Assert.Equal(claim.Token, item!["claimToken"].S);
        Assert.Equal("0", item["previous"].N);
        Assert.True(await factory.Get<MilestoneRecords>().ConfirmAsync(key, claim.Token!, cancel));
    }

    /// <summary>Research R8: a confirm that lands after the store's timeout is retried and counts as confirmed.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_confirm_that_lands_but_times_out_counts_as_confirmed()
    {
        var key = MilestoneRecords.TeamKey(Guid.NewGuid(), Guid.NewGuid());
        var cancel = TestContext.Current.CancellationToken;
        using var store = FlakyStore(2);
        var records = new MilestoneRecords(store, factory.Clock);

        var claim = await records.ClaimAsync(key, 25, cancel);

        Assert.True(await records.ConfirmAsync(key, claim.Token!, cancel));
        var item = await records.ReadAsync(key, cancel);
        Assert.Equal("25", item!["highest"].N);
        Assert.False(item.ContainsKey("pending"));
    }

    #endregion

    #region Private methods

    /// <summary>The worker's store over a client whose given <c>UpdateItem</c> calls land and then time out.</summary>
    private DynamoStore<NotificationStoreMarker> FlakyStore(params int[] timedOutUpdates)
    {
        var real = factory.Get<DynamoStore<NotificationStoreMarker>>();
        return new DynamoStore<NotificationStoreMarker>(LandedThenTimedOutClient.Create(real.Client, timedOutUpdates), real.Options, real.SectionName);
    }

    #endregion
}
