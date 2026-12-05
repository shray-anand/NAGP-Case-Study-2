// GET /_local/dead-letters: a read-only listing of a hosted function's dead-letter queue
// (specs/004-event-pipeline-streaks contracts/dispatcher-delivery.md, research R16), or of a
// queue target's (`queue=notification`, specs/007-notifications-reminders research R12). Local only:
// in AWS the same messages are read with the SQS console or CLI. Reading never deletes: messages
// are peeked with VisibilityTimeout 0.
import { ReceiveMessageCommand, type Message } from '@aws-sdk/client-sqs';

export const MAX_DEAD_LETTERS = 100;
/** Peeks stop after this many receives that found nothing new. */
const QUIET_RECEIVES = 2;
const MAX_RECEIVES = 30;

export interface DeadLetterEntry {
  messageId: string;
  sentAt: string | null;
  errorCode: string | null;
  errorMessage: string | null;
  eventId: string | null;
  source: string | null;
  detailType: string | null;
  correlationId: string | null;
  event: unknown;
}

/** `function` or `queue` names what was listed, and comes first. */
export type DeadLetterListing = ({ function: string } | { queue: string }) & {
  count: number;
  messages: DeadLetterEntry[];
};

/** The parts of an SQS client used here. */
export interface QueueReader {
  send(command: ReceiveMessageCommand): Promise<{ Messages?: Message[] }>;
}

export interface DeadLettersResponse {
  status: number;
  body: unknown;
}

const isObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value);

const stringOrNull = (value: unknown): string | null => (typeof value === 'string' ? value : null);

function toEntry(message: Message): DeadLetterEntry {
  let event: unknown = message.Body ?? null;
  try {
    event = JSON.parse(message.Body ?? 'null');
  } catch {
    // Keep the raw body: the listing must show what is there, even if it isn't JSON.
  }
  const detail = isObject(event) && isObject(event.detail) ? event.detail : {};
  const sentTimestamp = message.Attributes?.SentTimestamp;
  return {
    messageId: message.MessageId ?? '',
    sentAt: sentTimestamp ? new Date(Number(sentTimestamp)).toISOString() : null,
    errorCode: stringOrNull(message.MessageAttributes?.ErrorCode?.StringValue),
    errorMessage: stringOrNull(message.MessageAttributes?.ErrorMessage?.StringValue),
    eventId: stringOrNull(detail.eventId),
    source: isObject(event) ? stringOrNull(event.source) : null,
    detailType: isObject(event) ? stringOrNull(event['detail-type']) : null,
    correlationId: stringOrNull(detail.correlationId),
    event,
  };
}

/** Peeks at up to `limit` distinct messages in `queueUrl`, oldest first. `kind` names the listing's first member. */
export async function listDeadLetters(
  client: QueueReader,
  name: string,
  queueUrl: string,
  limit: number,
  kind: 'function' | 'queue' = 'function',
): Promise<DeadLetterListing> {
  const seen = new Map<string, DeadLetterEntry>();
  let quiet = 0;
  for (let receive = 0; receive < MAX_RECEIVES && quiet < QUIET_RECEIVES && seen.size < limit; receive++) {
    const result = await client.send(
      new ReceiveMessageCommand({
        QueueUrl: queueUrl,
        MaxNumberOfMessages: 10,
        VisibilityTimeout: 0,
        WaitTimeSeconds: 0,
        MessageAttributeNames: ['All'],
        MessageSystemAttributeNames: ['SentTimestamp'],
      }),
    );
    let fresh = 0;
    for (const message of result.Messages ?? []) {
      if (message.MessageId && !seen.has(message.MessageId)) {
        seen.set(message.MessageId, toEntry(message));
        fresh++;
      }
    }
    quiet = fresh === 0 ? quiet + 1 : 0;
  }
  const messages = [...seen.values()]
    .sort((a, b) => (a.sentAt ?? '').localeCompare(b.sentAt ?? ''))
    .slice(0, limit);
  const head = kind === 'function' ? { function: name } : { queue: name };
  return { ...head, count: messages.length, messages };
}

/**
 * Handles the query string of GET /_local/dead-letters: exactly one of `function` (a hosted
 * function's dead-letter queue, from `queues`) and `queue` (a queue target's, from `queueDeadLetters`).
 */
export async function handleDeadLetters(
  query: URLSearchParams,
  queues: ReadonlyMap<string, string>,
  client: QueueReader,
  queueDeadLetters: ReadonlyMap<string, string> = new Map(),
): Promise<DeadLettersResponse> {
  const functionName = query.get('function');
  const queueName = query.get('queue');
  if ((functionName === null) === (queueName === null)) {
    return { status: 400, body: { message: 'Exactly one of function and queue is required.' } };
  }
  const kind = functionName !== null ? 'function' : 'queue';
  const name = functionName ?? queueName ?? '';
  const known = kind === 'function' ? queues : queueDeadLetters;
  if (name === '') {
    return { status: 400, body: { message: `${kind} is required.` } };
  }
  const queueUrl = known.get(name);
  if (queueUrl === undefined) {
    return { status: 400, body: { message: `${kind} must be one of: ${[...known.keys()].join(', ') || '(none)'}.` } };
  }
  let limit = MAX_DEAD_LETTERS;
  const rawLimit = query.get('limit');
  if (rawLimit !== null) {
    if (!/^\d+$/.test(rawLimit) || Number(rawLimit) < 1 || Number(rawLimit) > MAX_DEAD_LETTERS) {
      return { status: 400, body: { message: `limit must be an integer from 1 to ${MAX_DEAD_LETTERS}.` } };
    }
    limit = Number(rawLimit);
  }
  try {
    return { status: 200, body: await listDeadLetters(client, name, queueUrl, limit, kind) };
  } catch {
    return { status: 503, body: { message: 'The dead-letter queue could not be read. Try again.' } };
  }
}
