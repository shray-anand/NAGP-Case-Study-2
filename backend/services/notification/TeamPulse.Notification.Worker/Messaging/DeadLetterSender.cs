using Amazon.SQS;
using Amazon.SQS.Model;

namespace TeamPulse.Notification.Messaging;

/// <summary>
/// Moves a message that failed a never-retry check to the notification dead-letter queue, in the
/// format D22 uses for the Lambdas (data-model.md section 10): the body unchanged, and the
/// attributes <c>RequestID</c> (a UUID), <c>ErrorCode</c> = <c>InvalidEvent</c> and
/// <c>ErrorMessage</c> (the check and the path, never a value).
/// </summary>
public sealed class DeadLetterSender
{
    #region Constants and fields

    /// <summary>The <c>ErrorCode</c> of a message the worker rejected.</summary>
    public const string InvalidEvent = "InvalidEvent";

    /// <summary>The SQS client.</summary>
    private readonly IAmazonSQS _client;

    /// <summary>The dead-letter queue's URL.</summary>
    private readonly string _deadLetterUrl;

    #endregion

    #region Constructors

    /// <summary>Creates the sender.</summary>
    /// <param name="client">The SQS client.</param>
    /// <param name="options">The validated settings, with <c>Queue__DeadLetterUrl</c>.</param>
    public DeadLetterSender(IAmazonSQS client, QueueOptions options)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        _client = client;
        _deadLetterUrl = options.DeadLetterUrl ?? throw new ArgumentException("A dead-letter queue URL is required.", nameof(options));
    }

    #endregion

    #region Public methods

    /// <summary>Sends <paramref name="body"/> to the dead-letter queue with the error attributes.</summary>
    /// <param name="body">The message body, unchanged.</param>
    /// <param name="errorMessage">The check and the path that failed, never a value.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>A task that completes when SQS accepted the message.</returns>
    public async Task SendAsync(string body, string errorMessage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentException.ThrowIfNullOrEmpty(errorMessage);
        await _client.SendMessageAsync(
            new SendMessageRequest
            {
                QueueUrl = _deadLetterUrl,
                MessageBody = body,
                MessageAttributes = new Dictionary<string, MessageAttributeValue>
                {
                    ["RequestID"] = Text(Guid.NewGuid().ToString("D")),
                    ["ErrorCode"] = Text(InvalidEvent),
                    ["ErrorMessage"] = Text(errorMessage),
                },
            },
            cancellationToken);
    }

    #endregion

    #region Private methods

    /// <summary>A string message attribute.</summary>
    private static MessageAttributeValue Text(string value) => new() { DataType = "String", StringValue = value };

    #endregion
}
