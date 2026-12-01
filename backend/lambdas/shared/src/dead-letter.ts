// The dead-letter message (specs/004-event-pipeline-streaks data-model.md section 7, research R3,
// system design D22). Lambda's own DLQ format: the body is the event exactly as the function
// received it, with RequestID, ErrorCode and ErrorMessage as message attributes. The consumer
// module sends never-retry events here itself; the local dispatcher sends events whose retries ran
// out. Both use these builders, so the operator reads one format.
import { SendMessageCommand, type MessageAttributeValue, type SQSClient } from '@aws-sdk/client-sqs';

/** `DeadLetter.ErrorMessage` is cut to this many characters, as Lambda does. */
export const MAX_ERROR_MESSAGE_LENGTH = 1024;

/** `DeadLetter.ErrorCode` for events the consumer can never process. */
export const INVALID_EVENT_ERROR_CODE = 'InvalidEvent';

export interface DeadLetterReason {
  /** `DeadLetter.RequestID`: the invocation that failed. */
  requestId: string;
  /** `DeadLetter.ErrorCode`: `InvalidEvent`, `"200"` (function error) or `Timeout`. */
  errorCode: string;
  /** `DeadLetter.ErrorMessage`: a reason that never contains event data values. */
  errorMessage: string;
}

/** The message attributes for a dead-lettered event. */
export function deadLetterAttributes(reason: DeadLetterReason): Record<string, MessageAttributeValue> {
  const message = reason.errorMessage.length > MAX_ERROR_MESSAGE_LENGTH
    ? reason.errorMessage.slice(0, MAX_ERROR_MESSAGE_LENGTH)
    : reason.errorMessage;
  return {
    RequestID: { DataType: 'String', StringValue: reason.requestId },
    ErrorCode: { DataType: 'String', StringValue: reason.errorCode },
    ErrorMessage: { DataType: 'String', StringValue: message.length > 0 ? message : '(no message)' },
  };
}

/** Sends `event`, unchanged, to `queueUrl` with the reason as attributes. */
export async function sendToDeadLetterQueue(
  client: SQSClient,
  queueUrl: string,
  event: unknown,
  reason: DeadLetterReason,
): Promise<void> {
  await client.send(
    new SendMessageCommand({
      QueueUrl: queueUrl,
      MessageBody: JSON.stringify(event),
      MessageAttributes: deadLetterAttributes(reason),
    }),
  );
}
