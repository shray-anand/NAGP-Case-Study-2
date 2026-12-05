using System.Globalization;
using System.Text;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// One throwaway ElasticMQ container for a whole test assembly, the same image Compose uses as the
/// SQS stand-in (specs/007-notifications-reminders research R15). Register it with
/// <c>[assembly: AssemblyFixture(typeof(ElasticMqContainerFixture))]</c>. Its configuration declares a
/// <c>test</c> queue with a <c>test-dlq</c> dead-letter queue after 5 receives, like
/// <c>infra/local/elasticmq/elasticmq.conf</c> does for <c>notification</c>. Test classes that must
/// not share messages create their own pair with <see cref="CreateQueuePairAsync"/>.
/// </summary>
public sealed class ElasticMqContainerFixture : IAsyncLifetime
{
    #region Constants and fields

    /// <summary>The ElasticMQ image, kept equal to the one in <c>compose.yaml</c>.</summary>
    public const string Image = "softwaremill/elasticmq-native:1.7.1";

    /// <summary>The placeholder key ElasticMQ accepts; it opens nothing.</summary>
    public const string PlaceholderKey = "local";

    /// <summary>The account segment of ElasticMQ's queue URLs.</summary>
    public const string Account = "000000000000";

    /// <summary>How many receives the declared and created queues allow before the redrive.</summary>
    public const int MaxReceiveCount = 5;

    /// <summary>ElasticMQ's port inside the container.</summary>
    private const int Port = 9324;

    /// <summary>The configuration: the declared test queue and its dead-letter queue.</summary>
    private const string Configuration = """
        include classpath("application.conf")
        rest-sqs {
          enabled = true
          bind-port = 9324
          bind-hostname = "0.0.0.0"
          sqs-limits = strict
        }
        queues {
          test {
            defaultVisibilityTimeout = 60 seconds
            receiveMessageWait = 0 seconds
            deadLettersQueue {
              name = "test-dlq"
              maxReceiveCount = 5
            }
          }
          test-dlq {
            defaultVisibilityTimeout = 30 seconds
            receiveMessageWait = 0 seconds
          }
        }
        """;

    /// <summary>The container, started by <see cref="InitializeAsync"/>.</summary>
    private readonly IContainer _container = new ContainerBuilder(Image)
        .WithPortBinding(Port, true)
        .WithResourceMapping(Encoding.UTF8.GetBytes(Configuration), "/opt/elasticmq.conf")
        // The startup line, not an HTTP probe: the HTTP wait escapes a query string in its path, and
        // ElasticMQ answers its root path without one with an error.
        .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged(@"ElasticMQ server \(.*\) started"))
        .Build();

    /// <summary>A client for sending, receiving and checks, created once the container runs.</summary>
    private AmazonSQSClient? _client;

    #endregion

    #region Properties

    /// <summary>The endpoint a service's <c>Queue__ServiceUrl</c> points at, for example <c>http://127.0.0.1:49153</c>.</summary>
    public string ServiceUrl =>
        string.Create(CultureInfo.InvariantCulture, $"http://{_container.Hostname}:{_container.GetMappedPublicPort(Port)}");

    /// <summary>The declared <c>test</c> queue's URL.</summary>
    public string QueueUrl => UrlOf("test");

    /// <summary>The declared <c>test-dlq</c> queue's URL.</summary>
    public string DeadLetterQueueUrl => UrlOf("test-dlq");

    /// <summary>A client for sending, receiving and checks.</summary>
    public IAmazonSQS Client => _client ?? throw new InvalidOperationException("The container isn't started yet.");

    #endregion

    #region Public methods

    /// <summary>Starts the container once, before the assembly's first test.</summary>
    /// <returns>A task that completes when the container accepts requests.</returns>
    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _client = new AmazonSQSClient(
            new BasicAWSCredentials(PlaceholderKey, PlaceholderKey),
            new AmazonSQSConfig { ServiceURL = ServiceUrl, AuthenticationRegion = "us-east-1" });
    }

    /// <summary>The URL of a queue in this container.</summary>
    /// <param name="name">The queue name.</param>
    /// <returns>The queue URL.</returns>
    public string UrlOf(string name) => $"{ServiceUrl}/{Account}/{name}";

    /// <summary>
    /// Creates a fresh queue, <c>&lt;prefix&gt;-&lt;guid&gt;</c>, and its dead-letter queue
    /// (<c>…-dlq</c>), with a redrive after <see cref="MaxReceiveCount"/> receives, so a test class
    /// has messages of its own.
    /// </summary>
    /// <param name="prefix">A queue name prefix, for example <c>notification</c>.</param>
    /// <param name="visibilityTimeoutSeconds">The queue's visibility timeout.</param>
    /// <param name="cancellationToken">Cancels the requests.</param>
    /// <returns>The queue's and the dead-letter queue's URLs.</returns>
    public async Task<(string QueueUrl, string DeadLetterQueueUrl)> CreateQueuePairAsync(
        string prefix, int visibilityTimeoutSeconds = 60, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        var name = $"{prefix}-{Guid.NewGuid():N}";
        await Client.CreateQueueAsync(new CreateQueueRequest { QueueName = name + "-dlq" }, cancellationToken);
        var attributes = await Client.GetQueueAttributesAsync(
            new GetQueueAttributesRequest { QueueUrl = UrlOf(name + "-dlq"), AttributeNames = ["QueueArn"] }, cancellationToken);
        await Client.CreateQueueAsync(
            new CreateQueueRequest
            {
                QueueName = name,
                Attributes = new Dictionary<string, string>
                {
                    ["VisibilityTimeout"] = visibilityTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
                    ["RedrivePolicy"] = string.Create(
                        CultureInfo.InvariantCulture,
                        $$"""{"deadLetterTargetArn":"{{attributes.QueueARN}}","maxReceiveCount":"{{MaxReceiveCount}}"}"""),
                },
            },
            cancellationToken);
        // ElasticMQ answers with its own address (port 9324), not the mapped port, so the URLs are built here.
        return (UrlOf(name), UrlOf(name + "-dlq"));
    }

    /// <summary>Receives up to 10 messages visible now, with every attribute, without deleting them.</summary>
    /// <param name="queueUrl">The queue.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The messages; empty when none is visible.</returns>
    public async Task<IReadOnlyList<Message>> PeekAsync(string queueUrl, CancellationToken cancellationToken = default)
    {
        var response = await Client.ReceiveMessageAsync(
            new ReceiveMessageRequest
            {
                QueueUrl = queueUrl,
                MaxNumberOfMessages = 10,
                WaitTimeSeconds = 0,
                VisibilityTimeout = 0,
                MessageAttributeNames = ["All"],
                MessageSystemAttributeNames = ["All"],
            },
            cancellationToken);
        return response.Messages ?? [];
    }

    /// <summary>How many messages a queue holds, visible or in flight.</summary>
    /// <param name="queueUrl">The queue.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The visible plus the in-flight messages.</returns>
    public async Task<int> CountAsync(string queueUrl, CancellationToken cancellationToken = default)
    {
        var response = await Client.GetQueueAttributesAsync(
            new GetQueueAttributesRequest
            {
                QueueUrl = queueUrl,
                AttributeNames = ["ApproximateNumberOfMessages", "ApproximateNumberOfMessagesNotVisible"],
            },
            cancellationToken);
        return response.ApproximateNumberOfMessages + response.ApproximateNumberOfMessagesNotVisible;
    }

    /// <summary>Removes the container after the assembly's last test.</summary>
    /// <returns>A task that completes when the container is gone.</returns>
    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        await _container.DisposeAsync();
    }

    #endregion
}
