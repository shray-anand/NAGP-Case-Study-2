using Microsoft.Extensions.Logging;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Rules;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// The delivery claim protocol against DynamoDB Local (research R7, data-model.md section 4, FR-009):
/// each exact notification is written once however often it is delivered, except the accepted
/// duplicate after a crash between writing and confirming.
/// </summary>
/// <param name="factory">The worker, with the recording sink and a clock tests can move.</param>
public sealed class DeliveryClaimTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Tests

    /// <summary>FR-009: the first delivery writes one entry and ends delivered; the second writes nothing.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_second_delivery_writes_nothing()
    {
        var entry = Badge();
        var deliverer = factory.Get<NotificationDeliverer>();

        Assert.Equal(DeliveryResult.Delivered, await deliverer.DeliverAsync(entry, TestContext.Current.CancellationToken));
        Assert.Equal(DeliveryResult.AlreadyDelivered, await deliverer.DeliverAsync(entry, TestContext.Current.CancellationToken));

        Assert.Single(factory.Sink.WithId(entry.NotificationId));
        var claim = await Claim(entry);
        Assert.Equal("delivered", claim!["state"].S);
        Assert.False(claim.ContainsKey("claimToken"));
        Assert.False(claim.ContainsKey("leaseUntil"));
        Assert.True(claim.ContainsKey("deliveredAt"));
        Assert.Single(factory.Logs.WithEvent("notification_delivered"), l => (string?)l["notificationId"] == entry.NotificationId);
    }

    /// <summary>FR-009, SC-003: ten concurrent copies of one notification write exactly one entry.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Ten_concurrent_copies_write_one_entry()
    {
        var entry = Badge();
        var deliverer = factory.Get<NotificationDeliverer>();
        factory.Sink.WriteDelay = TimeSpan.FromMilliseconds(300);
        try
        {
            var copies = Enumerable.Range(0, 10).Select(_ => Task.Run(async () =>
            {
                while (true)
                {
                    try
                    {
                        return await deliverer.DeliverAsync(entry, CancellationToken.None);
                    }
                    catch (RetryableFailure failure) when (failure.ErrorKind == RetryableFailure.ClaimHeld)
                    {
                        await Task.Delay(100);
                    }
                }
            }));
            var results = await Task.WhenAll(copies);

            Assert.Equal(1, results.Count(r => r == DeliveryResult.Delivered));
            Assert.Single(factory.Sink.WithId(entry.NotificationId));
        }
        finally
        {
            factory.Sink.WriteDelay = TimeSpan.Zero;
        }
    }

    /// <summary>Research R7: a live pending claim makes another copy fail retryably; after the lease it delivers.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_live_claim_is_held_until_its_lease_runs_out()
    {
        var entry = Badge();
        var claims = factory.Get<DeliveryClaims>();
        var deliverer = factory.Get<NotificationDeliverer>();
        var held = await claims.ClaimAsync(entry.NotificationId, null, TestContext.Current.CancellationToken);
        Assert.Equal(ClaimStatus.Claimed, held.Status);

        var failure = await Assert.ThrowsAsync<RetryableFailure>(() => deliverer.DeliverAsync(entry, TestContext.Current.CancellationToken));
        Assert.Equal(RetryableFailure.ClaimHeld, failure.ErrorKind);
        Assert.Empty(factory.Sink.WithId(entry.NotificationId));

        factory.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(DeliveryResult.Delivered, await deliverer.DeliverAsync(entry, TestContext.Current.CancellationToken));
        Assert.Single(factory.Sink.WithId(entry.NotificationId));

        // The first copy's confirm now fails: its claim was taken over.
        Assert.False(await claims.ConfirmAsync(entry.NotificationId, held.Token!, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Research R7: a crash between writing and confirming leaves the claim pending; after the lease a
    /// redelivery writes a second identical entry (the accepted duplicate) and confirms, so nothing is lost.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_crash_before_confirming_is_redelivered_once_more()
    {
        var entry = Badge();
        var claims = factory.Get<DeliveryClaims>();
        var claim = await claims.ClaimAsync(entry.NotificationId, null, TestContext.Current.CancellationToken);
        await factory.Sink.WriteAsync(entry, TestContext.Current.CancellationToken);
        Assert.Equal("pending", (await Claim(entry))!["state"].S);

        factory.Clock.Advance(TimeSpan.FromSeconds(31));
        var result = await factory.Get<NotificationDeliverer>().DeliverAsync(entry, TestContext.Current.CancellationToken);

        Assert.Equal(DeliveryResult.Delivered, result);
        var written = factory.Sink.WithId(entry.NotificationId);
        Assert.Equal(2, written.Count);
        Assert.Equal(written[0].Entry.Details.ToJsonString(), written[1].Entry.Details.ToJsonString());
        Assert.Equal("delivered", (await Claim(entry))!["state"].S);
        Assert.False(await claims.ConfirmAsync(entry.NotificationId, claim.Token!, TestContext.Current.CancellationToken));
    }

    /// <summary>Research R7 step 2: a sink failure releases the claim, so the retry delivers.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_sink_failure_releases_the_claim()
    {
        var entry = Badge();
        var deliverer = factory.Get<NotificationDeliverer>();
        factory.Sink.FailNext(1);

        await Assert.ThrowsAsync<SinkFailedException>(() => deliverer.DeliverAsync(entry, TestContext.Current.CancellationToken));
        Assert.Null(await Claim(entry));

        Assert.Equal(DeliveryResult.Delivered, await deliverer.DeliverAsync(entry, TestContext.Current.CancellationToken));
        Assert.Single(factory.Sink.WithId(entry.NotificationId));
    }

    /// <summary>Data-model.md section 4: a reminder's claim expires 10 days after its day; other claims are kept.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Only_reminder_claims_expire()
    {
        var day = new DateOnly(2026, 12, 4);
        var reminder = NotificationEntry.Reminder(Cause(), Guid.NewGuid(), day, [new OpenHabit(Guid.NewGuid(), "sleep")]);
        var badge = Badge();
        var deliverer = factory.Get<NotificationDeliverer>();
        await deliverer.DeliverAsync(reminder, TestContext.Current.CancellationToken);
        await deliverer.DeliverAsync(badge, TestContext.Current.CancellationToken);

        var expected = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, (await Claim(reminder))!["expiresAt"].N);
        Assert.False((await Claim(badge))!.ContainsKey("expiresAt"));
    }

    /// <summary>
    /// Research R7: a claim write that lands after the store's timeout is retried with the same
    /// token, which the claim then recognises as its own, so the notification is delivered at once
    /// instead of waiting out its own lease.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_claim_that_lands_but_times_out_is_kept_by_its_retry()
    {
        var entry = Badge();
        using var store = FlakyStore(1);
        var deliverer = Deliverer(store);

        Assert.Equal(DeliveryResult.Delivered, await deliverer.DeliverAsync(entry, TestContext.Current.CancellationToken));

        Assert.Single(factory.Sink.WithId(entry.NotificationId));
        Assert.Equal("delivered", (await Claim(entry))!["state"].S);
        Assert.Single(factory.Logs.WithEvent("notification_delivered"), l => (string?)l["notificationId"] == entry.NotificationId);
    }

    /// <summary>Research R7: a confirm that lands after the store's timeout is retried and counts as confirmed, not lost.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_confirm_that_lands_but_times_out_counts_as_confirmed()
    {
        var entry = Badge();
        using var store = FlakyStore(2);

        Assert.Equal(DeliveryResult.Delivered, await Deliverer(store).DeliverAsync(entry, TestContext.Current.CancellationToken));

        Assert.Single(factory.Sink.WithId(entry.NotificationId));
        Assert.Equal("delivered", (await Claim(entry))!["state"].S);
        Assert.Single(factory.Logs.WithEvent("notification_delivered"), l => (string?)l["notificationId"] == entry.NotificationId);
        Assert.DoesNotContain(factory.Logs.WithEvent("delivery_claim_lost"), l => (string?)l["notificationId"] == entry.NotificationId);
    }

    #endregion

    #region Private methods

    /// <summary>A badge notification for a new member, so each test has its own identity.</summary>
    private static NotificationEntry Badge() => NotificationEntry.BadgeAwarded(Cause(), Guid.NewGuid(), "first-step");

    /// <summary>A causing event.</summary>
    private static EventMessage Cause() => new(
        EventCatalog.ChallengeSource, "BadgeAwarded", Guid.NewGuid(), 1, DateTimeOffset.UtcNow, "claim-test", null, new object());

    /// <summary>The worker's store over a client whose given <c>UpdateItem</c> calls land and then time out.</summary>
    private DynamoStore<NotificationStoreMarker> FlakyStore(params int[] timedOutUpdates)
    {
        var real = factory.Get<DynamoStore<NotificationStoreMarker>>();
        return new DynamoStore<NotificationStoreMarker>(LandedThenTimedOutClient.Create(real.Client, timedOutUpdates), real.Options, real.SectionName);
    }

    /// <summary>A deliverer over the given store, the recording sink and the test clock.</summary>
    private NotificationDeliverer Deliverer(DynamoStore<NotificationStoreMarker> store) => new(
        new DeliveryClaims(store, factory.Clock), new MilestoneRecords(store, factory.Clock), factory.Sink, factory.Get<ILoggerFactory>());

    /// <summary>The claim item of an entry, or null.</summary>
    private Task<Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>?> Claim(NotificationEntry entry) =>
        factory.GetItemAsync($"DELIVERY#{entry.NotificationId}", "DELIVERY");

    #endregion
}
