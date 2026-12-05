using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Amazon.DynamoDBv2.Model;
using Amazon.SQS.Model;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Tests.Integration;

// One DynamoDB Local and one ElasticMQ container for the whole assembly; each factory creates its
// own table and its own queue pair.
[assembly: AssemblyFixture(typeof(DynamoDbContainerFixture))]
[assembly: AssemblyFixture(typeof(ElasticMqContainerFixture))]

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// Hosts the Notification worker against its own <c>notification-reminders</c> table in the
/// assembly's DynamoDB Local container and its own queue pair in the assembly's ElasticMQ container,
/// with a <see cref="RecordingNotificationSink"/> in place of the configured sink and a
/// <see cref="ShiftingClock"/> (T018). Set <see cref="Handlers"/>, <see cref="Settings"/> or
/// <see cref="ConfigureQueue"/> before the first use of the host. Disposal fails when a written entry
/// broke the entry schema.
/// </summary>
public sealed class NotificationWorkerFactory : TeamPulseFactory<Program>, IAsyncLifetime
{
    #region Constants and fields

    /// <summary>The account in EventBridge-shaped test messages.</summary>
    private const string Account = "000000000000";

    /// <summary>Whether the schema check has run.</summary>
    private bool _checked;

    #endregion

    #region Constructors

    /// <summary>A factory with a fresh table and queue pair, as an xUnit class fixture.</summary>
    /// <param name="dynamo">The assembly's DynamoDB Local container.</param>
    /// <param name="queues">The assembly's ElasticMQ container.</param>
    public NotificationWorkerFactory(DynamoDbContainerFixture dynamo, ElasticMqContainerFixture queues)
    {
        Dynamo = dynamo;
        Queues = queues;
        Sink = new RecordingNotificationSink(Clock);
    }

    #endregion

    #region Properties

    /// <summary>The assembly's DynamoDB Local container.</summary>
    public DynamoDbContainerFixture Dynamo { get; }

    /// <summary>The assembly's ElasticMQ container.</summary>
    public ElasticMqContainerFixture Queues { get; }

    /// <summary>This factory's table, created by <see cref="InitializeAsync"/>.</summary>
    public string Table { get; private set; } = string.Empty;

    /// <summary>This factory's notification queue.</summary>
    public string QueueUrl { get; private set; } = string.Empty;

    /// <summary>This factory's dead-letter queue.</summary>
    public string DeadLetterUrl { get; private set; } = string.Empty;

    /// <summary>The worker's clock.</summary>
    public ShiftingClock Clock { get; } = new();

    /// <summary>The sink every entry lands in.</summary>
    public RecordingNotificationSink Sink { get; }

    /// <summary>Settings added after the defaults, before the host starts.</summary>
    public Dictionary<string, string?> Settings { get; } = [];

    /// <summary>When set, these replace every registered handler.</summary>
    public IReadOnlyList<IEventHandler>? Handlers { get; set; }

    /// <summary>When set, changes the queue settings after binding (for example <c>VisibilityOverride</c>).</summary>
    public Action<QueueOptions>? ConfigureQueue { get; set; }

    #endregion

    #region Public methods

    /// <summary>Creates a factory with its own table and queues, for a test that needs its own settings.</summary>
    /// <param name="dynamo">The assembly's DynamoDB Local container.</param>
    /// <param name="queues">The assembly's ElasticMQ container.</param>
    /// <param name="configure">Sets handlers or settings before the host starts.</param>
    /// <returns>The factory, which the caller disposes.</returns>
    public static async Task<NotificationWorkerFactory> CreateAsync(
        DynamoDbContainerFixture dynamo, ElasticMqContainerFixture queues, Action<NotificationWorkerFactory>? configure = null)
    {
        var factory = new NotificationWorkerFactory(dynamo, queues);
        await factory.InitializeAsync();
        configure?.Invoke(factory);
        return factory;
    }

    /// <summary>Creates this factory's table and queue pair before the first test.</summary>
    /// <returns>A task that completes when both exist.</returns>
    public async ValueTask InitializeAsync()
    {
        if (Table.Length == 0)
        {
            Table = await Dynamo.CreateTableAsync("notification-reminders");
            (QueueUrl, DeadLetterUrl) = await Queues.CreateQueuePairAsync("notification");
        }
    }

    /// <summary>Starts the host, and with it the queue consumer.</summary>
    public void Start() => _ = Services;

    /// <summary>A service from the host.</summary>
    /// <typeparam name="T">The service type.</typeparam>
    /// <returns>The service.</returns>
    public T Get<T>()
        where T : notnull => Services.GetRequiredService<T>();

    /// <summary>
    /// An event as EventBridge delivers it to an SQS target (data-model.md section 10): the
    /// EventBridge fields, with the envelope as <c>detail</c>.
    /// </summary>
    /// <param name="source">The event's source.</param>
    /// <param name="detailType">The event's detail type.</param>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="eventId">The envelope's <c>eventId</c>; a new one when null.</param>
    /// <param name="correlationId">The correlation ID; a new one when null.</param>
    /// <param name="traceparent">A W3C <c>traceparent</c>, or null.</param>
    /// <param name="occurredAt">When the change happened; now when null.</param>
    /// <param name="schemaVersion">The data schema's version.</param>
    /// <returns>The message body.</returns>
    public static string EventBody(
        string source,
        string detailType,
        JsonObject data,
        Guid? eventId = null,
        string? correlationId = null,
        string? traceparent = null,
        DateTimeOffset? occurredAt = null,
        int schemaVersion = 1)
    {
        ArgumentNullException.ThrowIfNull(data);
        var at = (occurredAt ?? DateTimeOffset.UtcNow).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var detail = new JsonObject
        {
            ["eventId"] = (eventId ?? Guid.NewGuid()).ToString("D"),
            ["schemaVersion"] = schemaVersion,
            ["occurredAt"] = at,
            ["correlationId"] = correlationId ?? $"test-{Guid.NewGuid():N}",
        };
        if (traceparent is not null)
        {
            detail["traceparent"] = traceparent;
        }

        detail["data"] = data.DeepClone();
        return new JsonObject
        {
            ["version"] = "0",
            ["id"] = Guid.NewGuid().ToString("D"),
            ["detail-type"] = detailType,
            ["source"] = source,
            ["account"] = Account,
            ["time"] = at[..19] + "Z",
            ["region"] = "us-east-1",
            ["resources"] = new JsonArray(),
            ["detail"] = detail,
        }.ToJsonString();
    }

    /// <summary>Sends a message body to this factory's queue.</summary>
    /// <param name="body">The body.</param>
    /// <returns>A task that completes when the queue accepted it.</returns>
    public async Task SendRawAsync(string body) =>
        await Queues.Client.SendMessageAsync(new SendMessageRequest { QueueUrl = QueueUrl, MessageBody = body }, TestContext.Current.CancellationToken);

    /// <summary>Sends an event to this factory's queue and returns its <c>eventId</c>.</summary>
    /// <param name="source">The event's source.</param>
    /// <param name="detailType">The event's detail type.</param>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="correlationId">The correlation ID; a new one when null.</param>
    /// <param name="traceparent">A W3C <c>traceparent</c>, or null.</param>
    /// <param name="occurredAt">When the change happened; now when null.</param>
    /// <param name="eventId">The <c>eventId</c>; a new one when null.</param>
    /// <returns>The event's <c>eventId</c>.</returns>
    public async Task<Guid> SendEventAsync(
        string source,
        string detailType,
        JsonObject data,
        string? correlationId = null,
        string? traceparent = null,
        DateTimeOffset? occurredAt = null,
        Guid? eventId = null)
    {
        var id = eventId ?? Guid.NewGuid();
        await SendRawAsync(EventBody(source, detailType, data, id, correlationId, traceparent, occurredAt));
        return id;
    }

    /// <summary>Sends a test event to this factory's queue and returns its <c>eventId</c>.</summary>
    /// <param name="testEvent">The event.</param>
    /// <param name="correlationId">The correlation ID; a new one when null.</param>
    /// <param name="occurredAt">When the change happened; now when null.</param>
    /// <param name="traceparent">A W3C <c>traceparent</c>, or null.</param>
    /// <param name="eventId">The <c>eventId</c>; a new one when null.</param>
    /// <returns>The event's <c>eventId</c>.</returns>
    public Task<Guid> SendAsync(
        TestEvent testEvent, string? correlationId = null, DateTimeOffset? occurredAt = null, string? traceparent = null, Guid? eventId = null)
    {
        ArgumentNullException.ThrowIfNull(testEvent);
        return SendEventAsync(testEvent.Source, testEvent.DetailType, testEvent.Data, correlationId, traceparent, occurredAt, eventId);
    }

    /// <summary>Sends events one by one and waits until the queue has drained.</summary>
    /// <param name="events">The events.</param>
    /// <returns>A task that completes when every event is handled.</returns>
    public async Task SendAllAndDrainAsync(params TestEvent[] events)
    {
        ArgumentNullException.ThrowIfNull(events);
        foreach (var testEvent in events)
        {
            await SendAsync(testEvent);
        }

        await WaitUntilDrainedAsync();
    }

    /// <summary>The <c>event_processed</c> outcomes logged for an event.</summary>
    /// <param name="eventId">The event.</param>
    /// <returns>The outcomes, in log order.</returns>
    public IReadOnlyList<string?> OutcomesOf(Guid eventId) =>
        [.. Logs.WithEvent("event_processed").Where(l => Equals(l["eventId"], eventId)).Select(l => (string?)l["outcome"])];

    /// <summary>Waits until the queue holds no message, visible or in flight.</summary>
    /// <param name="timeout">How long to wait; 30 s when null.</param>
    /// <returns>A task that completes when the queue is empty.</returns>
    public Task WaitUntilDrainedAsync(TimeSpan? timeout = null) =>
        WaitForAsync(async () => await Queues.CountAsync(QueueUrl, TestContext.Current.CancellationToken) == 0, timeout, "the queue to drain");

    /// <summary>Waits until <paramref name="condition"/> holds, polling every 100 ms.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="timeout">How long to wait; 30 s when null.</param>
    /// <param name="what">What is awaited, for the failure message.</param>
    /// <returns>A task that completes when the condition holds.</returns>
    public static async Task WaitForAsync(Func<Task<bool>> condition, TimeSpan? timeout = null, string what = "the condition")
    {
        ArgumentNullException.ThrowIfNull(condition);
        var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        while (!await condition())
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail($"Timed out waiting for {what}.");
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Waits until <paramref name="condition"/> holds, polling every 100 ms.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="timeout">How long to wait; 30 s when null.</param>
    /// <param name="what">What is awaited, for the failure message.</param>
    /// <returns>A task that completes when the condition holds.</returns>
    public static Task WaitForAsync(Func<bool> condition, TimeSpan? timeout = null, string what = "the condition") =>
        WaitForAsync(() => Task.FromResult(condition()), timeout, what);

    /// <summary>Reads one item of this factory's table with a consistent read, or null.</summary>
    /// <param name="pk">The partition key.</param>
    /// <param name="sk">The sort key.</param>
    /// <returns>The item, or null.</returns>
    public async Task<Dictionary<string, AttributeValue>?> GetItemAsync(string pk, string sk)
    {
        var response = await Dynamo.Client.GetItemAsync(
            new GetItemRequest
            {
                TableName = Table,
                Key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk }, ["sk"] = new() { S = sk } },
                ConsistentRead = true,
            },
            TestContext.Current.CancellationToken);
        return response.Item is { Count: > 0 } item ? item : null;
    }

    /// <summary>The messages in this factory's dead-letter queue, read without removing them.</summary>
    /// <returns>The messages.</returns>
    public Task<IReadOnlyList<Message>> PeekDeadLettersAsync() => Queues.PeekAsync(DeadLetterUrl, TestContext.Current.CancellationToken);

    /// <summary>Parses a JSON body.</summary>
    /// <param name="json">The JSON.</param>
    /// <returns>The root element.</returns>
    public static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    #endregion

    #region Protected methods

    /// <summary>
    /// Points the worker at this factory's queues and table, uses short receives, and swaps in the
    /// recording sink, the clock and, when set, the test handlers.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.ConfigureWebHost(builder);
        if (Table.Length == 0)
        {
            throw new InvalidOperationException("The table and queues haven't been created yet.");
        }

        var settings = new Dictionary<string, string?>
        {
            ["AWS_REGION"] = "us-east-1",
            ["Queue:Url"] = QueueUrl,
            ["Queue:DeadLetterUrl"] = DeadLetterUrl,
            ["Queue:ServiceUrl"] = Queues.ServiceUrl,
            ["Queue:WaitTimeSeconds"] = "1",
            ["Reminders:ServiceUrl"] = Dynamo.ServiceUrl,
            ["Reminders:TableName"] = Table,
            // Generous: every test class shares one DynamoDB Local container.
            ["Reminders:TimeoutMs"] = "10000",
            // Replaced by the recording sink below; cloudwatch needs no endpoint to validate.
            ["NotificationLog:Target"] = "cloudwatch",
            ["NotificationLog:LogGroupName"] = "/teampulse/test-notifications",
        };
        foreach (var (key, value) in Settings)
        {
            settings[key] = value;
        }

        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(settings));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<INotificationSink>();
            services.AddSingleton<INotificationSink>(Sink);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            if (Handlers is { } handlers)
            {
                services.RemoveAll<IEventHandler>();
                foreach (var handler in handlers)
                {
                    services.AddSingleton(handler);
                }
            }

            if (ConfigureQueue is { } configure)
            {
                services.PostConfigure(configure);
            }
        });
    }

    /// <summary>Disposes the host, then checks once that every written entry matched the entry schema.</summary>
    /// <param name="disposing">True when called from <c>Dispose</c>.</param>
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && !_checked)
        {
            _checked = true;
            Sink.AssertValid();
        }
    }

    #endregion
}
