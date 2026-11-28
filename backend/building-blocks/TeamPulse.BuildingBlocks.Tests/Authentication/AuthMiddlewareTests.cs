using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Trace;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Logging;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Authentication;

/// <summary><see cref="TeamPulseAuthMiddleware"/>: the caller resolved once per request (system design D19).</summary>
public sealed class AuthMiddlewareTests
{
    #region Tests

    /// <summary>An authenticated request carries the resolved caller as a feature, which endpoint parameters read.</summary>
    [Fact]
    public async Task An_authenticated_request_has_the_caller_feature()
    {
        await using var app = await TeamPulseTestHost.StartAsync(api => api.MapGet("/caller", (HttpContext http, CallerContext caller) =>
            Results.Ok(new
            {
                fromFeature = http.Features.Get<ICallerFeature>()?.Caller,
                bound = caller,
            })));

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/caller", TestTokens.Instance.Create(Roles.Manager));

        app.AssertAccepted(response);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement;
        foreach (var caller in new[] { body.GetProperty("fromFeature"), body.GetProperty("bound") })
        {
            Assert.Equal("user-123", caller.GetProperty("userId").GetString());
            Assert.Equal("manager", caller.GetProperty("role").GetString());
            Assert.Equal("team-1", caller.GetProperty("teamId").GetString());
            Assert.Equal("team-1", caller.GetProperty("managedTeamId").GetString());
        }
    }

    /// <summary>Every entry logged while an authenticated request runs carries the caller's opaque fields.</summary>
    [Fact]
    public async Task Log_entries_during_an_authenticated_request_carry_the_caller()
    {
        await using var app = await TeamPulseTestHost.StartAsync(api => api.MapGet("/work", (ILogger<AuthMiddlewareTests> logger) =>
        {
            logger.LogInformation("caller-scoped entry");
            return Results.Ok();
        }));

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/work", TestTokens.Instance.Create(Roles.Employee));

        app.AssertAccepted(response);
        var entry = Assert.Single(app.Logs.Entries, e => e.Message == "caller-scoped entry");
        Assert.Equal("user-123", entry[TeamPulseAuthMiddleware.CallerIdKey]);
        Assert.Equal("employee", entry[TeamPulseAuthMiddleware.CallerRoleKey]);
        Assert.Equal("team-1", entry[TeamPulseAuthMiddleware.CallerTeamIdKey]);
    }

    /// <summary>An anonymous request has no caller feature and no caller fields in its logs.</summary>
    [Fact]
    public async Task An_anonymous_request_passes_through_without_a_caller()
    {
        await using var app = await TeamPulseTestHost.StartAsync(api => api.MapGet("/open", (HttpContext http, ILogger<AuthMiddlewareTests> logger) =>
        {
            logger.LogInformation("anonymous entry");
            return Results.Ok(new { hasCaller = http.Features.Get<ICallerFeature>() is not null });
        }).AllowAnonymous());

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/open");

        app.AssertAccepted(response);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement;
        Assert.False(body.GetProperty("hasCaller").GetBoolean());
        var entry = Assert.Single(app.Logs.Entries, e => e.Message == "anonymous entry");
        Assert.Null(entry[TeamPulseAuthMiddleware.CallerIdKey]);
    }

    /// <summary>The request's trace span is tagged with the caller's ID and role.</summary>
    [Fact]
    public async Task The_request_span_is_tagged_with_the_caller()
    {
        var spans = new List<Activity>();
        await using var app = await TeamPulseTestHost.StartAsync(
            api => api.MapGet("/traced", () => Results.Ok()),
            configure: builder => builder.Services.ConfigureOpenTelemetryTracerProvider(t => t.AddInMemoryExporter(spans)));

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/traced", TestTokens.Instance.Create(Roles.Admin));
        app.AssertAccepted(response);

        var tracer = app.App.Services.GetRequiredService<TracerProvider>();
        var deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 5;
        Activity? span = null;
        while (span is null && Stopwatch.GetTimestamp() < deadline)
        {
            tracer.ForceFlush();
            lock (spans)
            {
                // The listener is process-wide, so other tests' hosts add spans too: pick this request's.
                span = spans.ToArray().FirstOrDefault(s =>
                    s.Kind == ActivityKind.Server && s.GetTagItem("url.path") as string == $"{TeamPulseTestHost.Prefix}/traced");
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.NotNull(span);
        Assert.Equal("user-123", span.GetTagItem(TeamPulseAuthMiddleware.UserIdTag));
        Assert.Equal("admin", span.GetTagItem(TeamPulseAuthMiddleware.RoleTag));
    }

    /// <summary>
    /// The JSON formatter writes the caller fields, and an audit event's own <c>userId</c> and
    /// <c>role</c> (the target of the change) are kept, not replaced by the caller's.
    /// </summary>
    [Fact]
    public void The_formatter_writes_caller_fields_next_to_the_event_fields()
    {
        var formatter = new TeamPulseJsonFormatter(new StaticOptions(new TeamPulseJsonFormatterOptions { Service = "test" }));
        var scopes = new LoggerExternalScopeProvider();
        using var scope = scopes.Push(new KeyValuePair<string, object?>[]
        {
            new(TeamPulseAuthMiddleware.CallerIdKey, "admin-1"),
            new(TeamPulseAuthMiddleware.CallerRoleKey, "admin"),
            new(TeamPulseAuthMiddleware.CallerTeamIdKey, "team-9"),
        });
        var state = new List<KeyValuePair<string, object?>> { new("userId", "target-7"), new("role", "manager") };
        var entry = new Microsoft.Extensions.Logging.Abstractions.LogEntry<List<KeyValuePair<string, object?>>>(
            LogLevel.Information, "TeamPulse.Test", new EventId(2004, "role_changed"), state, null, (_, _) => "changed");

        using var writer = new StringWriter();
        formatter.Write(in entry, scopes, writer);
        var root = JsonDocument.Parse(writer.ToString()).RootElement;

        Assert.Equal("admin-1", root.GetProperty("callerId").GetString());
        Assert.Equal("admin", root.GetProperty("callerRole").GetString());
        Assert.Equal("team-9", root.GetProperty("callerTeamId").GetString());
        Assert.Equal("target-7", root.GetProperty("userId").GetString());
        Assert.Equal("manager", root.GetProperty("role").GetString());
    }

    #endregion

    #region Nested types

    /// <summary>Formatter options that never change.</summary>
    /// <param name="value">The options.</param>
    private sealed class StaticOptions(TeamPulseJsonFormatterOptions value) : Microsoft.Extensions.Options.IOptionsMonitor<TeamPulseJsonFormatterOptions>
    {
        /// <inheritdoc />
        public TeamPulseJsonFormatterOptions CurrentValue => value;

        /// <inheritdoc />
        public TeamPulseJsonFormatterOptions Get(string? name) => value;

        /// <inheritdoc />
        public IDisposable? OnChange(Action<TeamPulseJsonFormatterOptions, string?> listener) => null;
    }

    #endregion
}
