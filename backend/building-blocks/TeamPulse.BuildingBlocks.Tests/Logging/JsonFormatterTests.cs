using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Logging;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Logging;

/// <summary>The JSON log format (data-model.md section 4, FR-017, research R2).</summary>
public sealed class JsonFormatterTests
{
    #region Constants and fields

    /// <summary>The formatter under test, for a service named <c>test</c>.</summary>
    private static readonly TeamPulseJsonFormatter Formatter = new(new FixedOptions(new TeamPulseJsonFormatterOptions { Service = "test" }));

    #endregion

    #region Tests

    /// <summary>
    /// Every line logged during a request is a single-line, flat JSON object with the required fields
    /// and the request's correlation ID, and never contains the bearer token or the request body (FR-017).
    /// </summary>
    [Fact]
    public async Task Every_line_written_during_a_request_is_one_flat_json_object()
    {
        var lines = new ConcurrentQueue<string>();
        await using var app = await TeamPulseTestHost.StartAsync(
            api => api.MapPost("/echo", (HttpRequest request, ILogger<JsonFormatterTests> logger) =>
            {
                logger.LogInformation("Handled an echo request");
                return Results.Ok();
            }),
            configure: builder => builder.Logging.AddProvider(new FormattingProvider(lines)));
        var token = TestTokens.Instance.Create();
        const string body = "{\"note\":\"private wellness note\"}";

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{TeamPulseTestHost.Prefix}/echo", UriKind.Relative))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-Correlation-ID", "fmt-test-1");
        using var response = await app.Client.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        Assert.NotEmpty(lines);
        foreach (var line in lines)
        {
            Assert.DoesNotContain('\n', line.TrimEnd('\n'));
            Assert.DoesNotContain(token, line, StringComparison.Ordinal);
            Assert.DoesNotContain("private wellness note", line, StringComparison.Ordinal);
            using var json = JsonDocument.Parse(line);
            AssertRequiredFields(json.RootElement);
            Assert.All(json.RootElement.EnumerateObject(), p => Assert.NotEqual(JsonValueKind.Object, p.Value.ValueKind));
        }

        var handled = lines.Select(l => JsonDocument.Parse(l).RootElement).Single(e => e.GetProperty("message").GetString() == "Handled an echo request");
        Assert.Equal("fmt-test-1", handled.GetProperty("correlationId").GetString());
        Assert.Equal("test", handled.GetProperty("service").GetString());
        Assert.Equal(typeof(JsonFormatterTests).FullName, handled.GetProperty("category").GetString());
    }

    /// <summary>An entry logged inside an activity carries that activity's trace and span IDs (R2).</summary>
    [Fact]
    public void An_entry_inside_an_activity_has_trace_and_span_ids()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "formatter-test",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        using var source = new ActivitySource("formatter-test");
        using var activity = source.StartActivity("work");
        Assert.NotNull(activity);

        var root = Format(LogLevel.Information, new EventId(0), "inside a trace");

        Assert.Equal(activity.TraceId.ToHexString(), root.GetProperty("traceId").GetString());
        Assert.Equal(activity.SpanId.ToHexString(), root.GetProperty("spanId").GetString());
    }

    /// <summary>An entry logged outside any request has every required field and simply omits the correlation, trace and span IDs.</summary>
    [Fact]
    public void A_startup_entry_outside_any_request_is_valid_without_correlation_or_trace()
    {
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            var root = Format(LogLevel.Warning, new EventId(0), "starting up");

            AssertRequiredFields(root);
            Assert.Equal("Warning", root.GetProperty("level").GetString());
            Assert.False(root.TryGetProperty("correlationId", out _));
            Assert.False(root.TryGetProperty("traceId", out _));
            Assert.False(root.TryGetProperty("spanId", out _));
        }
        finally
        {
            Activity.Current = previous;
        }
    }

    /// <summary>A catalog event's <c>EventId</c> name is written as the <c>eventName</c> field that dashboards count by.</summary>
    [Fact]
    public void The_event_name_comes_from_the_event_id_name()
    {
        var root = Format(LogLevel.Warning, new EventId(1001, "auth_failed"), "rejected");

        Assert.Equal("auth_failed", root.GetProperty("eventName").GetString());
    }

    /// <summary>PascalCase framework event names are not written as <c>eventName</c>, so metric filters see only catalog events.</summary>
    [Fact]
    public void Framework_event_names_are_not_countable_events()
    {
        var root = Format(LogLevel.Information, new EventId(1, "RequestStarting"), "framework");

        Assert.False(root.TryGetProperty("eventName", out _));
    }

    /// <summary>Template properties become top-level fields, the original template is dropped, and an exception is written out.</summary>
    [Fact]
    public void Structured_properties_are_flat_fields_and_exceptions_are_included()
    {
        var state = new List<KeyValuePair<string, object?>>
        {
            new("reason", "expired"),
            new("count", 3),
            new("{OriginalFormat}", "Failed: {reason} {count}"),
        };
        var entry = new LogEntry<IReadOnlyList<KeyValuePair<string, object?>>>(
            LogLevel.Error, "TeamPulse.Test", new EventId(0), state, new InvalidOperationException("boom"), (_, _) => "Failed: expired 3");

        var root = Write(entry, scopes: null);

        Assert.Equal("expired", root.GetProperty("reason").GetString());
        Assert.Equal(3, root.GetProperty("count").GetInt32());
        Assert.False(root.TryGetProperty("{OriginalFormat}", out _));
        Assert.Contains("boom", root.GetProperty("exception").GetString(), StringComparison.Ordinal);
    }

    #endregion

    #region Private methods

    /// <summary>Asserts the fields every line must have (data-model.md section 4): a UTC timestamp, level, service, category and message.</summary>
    private static void AssertRequiredFields(JsonElement root)
    {
        Assert.True(DateTimeOffset.TryParse(root.GetProperty("timestamp").GetString(), out var timestamp));
        Assert.Equal(TimeSpan.Zero, timestamp.Offset);
        Assert.False(string.IsNullOrEmpty(root.GetProperty("level").GetString()));
        Assert.False(string.IsNullOrEmpty(root.GetProperty("service").GetString()));
        Assert.False(string.IsNullOrEmpty(root.GetProperty("category").GetString()));
        Assert.True(root.TryGetProperty("message", out _));
    }

    /// <summary>Formats a plain message entry with no scopes and parses the resulting line.</summary>
    private static JsonElement Format(LogLevel level, EventId eventId, string message) =>
        Write(new LogEntry<string>(level, "TeamPulse.Test", eventId, message, null, (s, _) => s), scopes: null);

    /// <summary>Formats one entry and parses the resulting line into a detached JSON element.</summary>
    private static JsonElement Write<TState>(LogEntry<TState> entry, IExternalScopeProvider? scopes)
    {
        using var writer = new StringWriter();
        Formatter.Write(in entry, scopes, writer);
        return JsonDocument.Parse(writer.ToString()).RootElement.Clone();
    }

    #endregion

    #region Nested types

    /// <summary>Formatter options that never change.</summary>
    /// <param name="value">The options.</param>
    private sealed class FixedOptions(TeamPulseJsonFormatterOptions value) : IOptionsMonitor<TeamPulseJsonFormatterOptions>
    {
        /// <inheritdoc />
        public TeamPulseJsonFormatterOptions CurrentValue => value;

        /// <inheritdoc />
        public TeamPulseJsonFormatterOptions Get(string? name) => value;

        /// <inheritdoc />
        public IDisposable? OnChange(Action<TeamPulseJsonFormatterOptions, string?> listener) => null;
    }

    /// <summary>Runs every log call through the formatter, as the console logger does.</summary>
    /// <param name="lines">Receives each formatted line.</param>
    private sealed class FormattingProvider(ConcurrentQueue<string> lines) : ILoggerProvider, ISupportExternalScope
    {
        /// <summary>The scopes the host shares with its loggers, replaced by <see cref="SetScopeProvider"/>.</summary>
        private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => new FormattingLogger(categoryName, this);

        /// <summary>Uses the host's scope provider, so formatted lines see the request's scopes.</summary>
        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

        /// <summary>Does nothing: the provider holds no resources.</summary>
        public void Dispose()
        {
        }

        /// <summary>A logger that formats each call into one line on its owner's queue.</summary>
        /// <param name="category">The logger category.</param>
        /// <param name="owner">The provider that holds the scopes and the lines.</param>
        private sealed class FormattingLogger(string category, FormattingProvider owner) : ILogger
        {
            /// <summary>Pushes the scope onto the owner's shared scope provider.</summary>
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => owner._scopes.Push(state);

            /// <summary>Formats every level except <see cref="LogLevel.None"/>.</summary>
            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            /// <summary>Formats the call with the active scopes and queues the line, skipping entries the formatter drops.</summary>
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                using var writer = new StringWriter();
                Formatter.Write(new LogEntry<TState>(logLevel, category, eventId, state, exception, formatter), owner._scopes, writer);
                var line = writer.ToString();
                if (line.Length > 0)
                {
                    owner.Lines.Enqueue(line);
                }
            }
        }

        /// <summary>Every line formatted so far.</summary>
        public ConcurrentQueue<string> Lines => lines;
    }

    #endregion
}
