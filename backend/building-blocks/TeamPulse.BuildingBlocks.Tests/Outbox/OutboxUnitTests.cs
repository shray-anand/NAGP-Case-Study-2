using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.BuildingBlocks.Testing;
using OutboxRecorder = TeamPulse.BuildingBlocks.Persistence.Outbox.Outbox;

namespace TeamPulse.BuildingBlocks.Tests.Outbox;

/// <summary>Recording events and the publisher's backoff, with no database (research R3, R4).</summary>
public sealed class OutboxUnitTests
{
    #region Constants and fields

    /// <summary>The fixed recording time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    #endregion

    #region Tests

    /// <summary>
    /// <c>Add</c> builds a row whose ID is the envelope's version 7 <c>eventId</c>, whose detail
    /// carries the request's correlation ID and <c>traceparent</c>, and whose <c>occurred_at</c> and
    /// <c>next_attempt_at</c> are the clock's time.
    /// </summary>
    [Fact]
    public async Task Add_records_the_envelope_with_the_request_context()
    {
        await using var app = await TeamPulseTestHost.StartAsync(api => api.MapGet("/record", () =>
        {
            using var db = new OutboxTestContext();
            var message = new OutboxRecorder(db, new FixedTimeProvider(Now)).Add("HabitCreated", 1, new { habitId = "h-1", note = (string?)null });
            var tracked = db.ChangeTracker.Entries<OutboxMessage>().Single().Entity;
            return Results.Ok(new
            {
                message.Id,
                message.DetailType,
                message.Detail,
                message.OccurredAt,
                message.NextAttemptAt,
                message.Attempts,
                message.PublishedAt,
                Tracked = ReferenceEquals(message, tracked),
                Traceparent = OutboxRecorder.Traceparent(Activity.Current),
            });
        }).AllowAnonymous());

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/record", headers: ("X-Correlation-ID", "outbox-corr-7"));
        var recorded = await response.Content.ReadFromJsonAsync<RecordedDto>(TestContext.Current.CancellationToken);

        Assert.NotNull(recorded);
        Assert.True(recorded.Tracked);
        Assert.Equal(7, recorded.Id.Version);
        Assert.Equal("HabitCreated", recorded.DetailType);
        Assert.Equal(Now, recorded.OccurredAt);
        Assert.Equal(Now, recorded.NextAttemptAt);
        Assert.Equal(0, recorded.Attempts);
        Assert.Null(recorded.PublishedAt);

        using var detail = JsonDocument.Parse(recorded.Detail);
        var envelope = detail.RootElement;
        Assert.Equal(recorded.Id, envelope.GetProperty("eventId").GetGuid());
        Assert.Equal(1, envelope.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(Now, envelope.GetProperty("occurredAt").GetDateTimeOffset());
        Assert.Equal("outbox-corr-7", envelope.GetProperty("correlationId").GetString());
        Assert.NotNull(recorded.Traceparent);
        Assert.Equal(recorded.Traceparent, envelope.GetProperty("traceparent").GetString());
        Assert.Equal("h-1", envelope.GetProperty("data").GetProperty("habitId").GetString());
        Assert.Equal(JsonValueKind.Null, envelope.GetProperty("data").GetProperty("note").ValueKind);
    }

    /// <summary>Outside a request there is still a valid correlation ID, so the envelope matches its schema.</summary>
    [Fact]
    public void Add_outside_a_request_generates_a_correlation_id()
    {
        using var db = new OutboxTestContext();

        var message = new OutboxRecorder(db, new FixedTimeProvider(Now)).Add("HabitCreated", 1, new { habitId = "h-1" });

        using var detail = JsonDocument.Parse(message.Detail);
        Assert.Matches("^[A-Za-z0-9._-]{1,64}$", detail.RootElement.GetProperty("correlationId").GetString());
    }

    /// <summary>After failures 1, 2, 5 and 10 the next attempt is 2, 4, 30 and 30 seconds away, with a 30 s cap (research R4).</summary>
    /// <param name="failures">Failed attempts so far.</param>
    /// <param name="seconds">The expected wait.</param>
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(5, 30)]
    [InlineData(10, 30)]
    public void Backoff_doubles_up_to_the_cap(int failures, int seconds)
    {
        var message = OutboxMessage.Create(Guid.CreateVersion7(), "HabitCreated", "{}", Now);
        var options = new OutboxOptions { MaxBackoffMs = 30000 };

        for (var i = 0; i < failures; i++)
        {
            message.MarkFailed("ThrottlingException", Now, options.MaxBackoff);
        }

        Assert.Equal(failures, message.Attempts);
        Assert.Equal(Now.AddSeconds(seconds), message.NextAttemptAt);
        Assert.Equal("ThrottlingException", message.LastError);
    }

    /// <summary>A long error code is cut to the column's 64 characters, and publishing clears it.</summary>
    [Fact]
    public void Error_codes_are_truncated_and_cleared_on_publish()
    {
        var message = OutboxMessage.Create(Guid.CreateVersion7(), "HabitCreated", "{}", Now);

        message.MarkFailed(new string('E', 100), Now, TimeSpan.FromSeconds(30));
        Assert.Equal(64, message.LastError!.Length);

        message.MarkPublished(Now);
        Assert.Equal(Now, message.PublishedAt);
        Assert.Null(message.LastError);
    }

    #endregion

    #region Nested types

    /// <summary>The recording endpoint's response, as read back.</summary>
    /// <param name="Id">The row's ID.</param>
    /// <param name="DetailType">The row's detail type.</param>
    /// <param name="Detail">The row's envelope JSON.</param>
    /// <param name="OccurredAt">The row's recording time.</param>
    /// <param name="NextAttemptAt">The row's next attempt.</param>
    /// <param name="Attempts">The row's failed attempts.</param>
    /// <param name="PublishedAt">The row's publish time.</param>
    /// <param name="Tracked">Whether the row is the one in the change tracker.</param>
    /// <param name="Traceparent">The request's traceparent.</param>
    private sealed record RecordedDto(
        Guid Id, string DetailType, string Detail, DateTimeOffset OccurredAt, DateTimeOffset NextAttemptAt,
        int Attempts, DateTimeOffset? PublishedAt, bool Tracked, string? Traceparent);

    #endregion
}
