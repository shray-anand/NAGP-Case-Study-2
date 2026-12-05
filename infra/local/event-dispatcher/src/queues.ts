// SQS targets, the local stand-in for EventBridge → SQS (specs/007-notifications-reminders
// research R12, contracts/queue-delivery.md). Kept apart from functions.ts and delivery.ts:
// - each accepted entry is sent once per matched queue, after PutEvents has been answered, with the
//   same EventBridge event a Lambda target receives and no message attributes;
// - a failed send is retried after base × 2^(attempt−1), 1 + retryAttempts attempts in all, then
//   logged as event_forward_failed with final: true. Pending retries live in memory.
import { SendMessageCommand } from '@aws-sdk/client-sqs';
import { settingPrefix } from '@teampulse/lambda-shared';
import { toLambdaEvent, type AcceptedEntry } from './delivery.ts';
import { log } from './log.ts';
import type { Router } from './routing.ts';

/** An accepted entry with the queues its rules matched (put-events.ts). */
export interface RoutedEntry extends AcceptedEntry {
  /** The queues to forward to. */
  queues: string[];
}

/** The parts of an SQS client used here. */
export interface QueueSender {
  send(command: SendMessageCommand): Promise<unknown>;
}

export interface ForwarderOptions {
  sender: QueueSender;
  /** The URL of each queue a rule or schedule targets. */
  queueUrls: ReadonlyMap<string, string>;
  retryAttempts: number;
  retryBaseDelayMs: number;
  region: string;
  /** Schedules a retry. Tests inject a fake clock. */
  setTimer?(fn: () => void, ms: number): void;
}

/** What a forwarded message is logged with. Identifiers only, never `data`. */
export interface ForwardFields {
  busEventId?: string;
  eventId?: string;
  detailType: string;
  correlationId?: string;
}

/** The queue URL setting of `queue`: `notification` → `NOTIFICATION_QUEUE_URL`. */
export function queueUrlSetting(queue: string): string {
  return `${settingPrefix(queue)}_QUEUE_URL`;
}

/** The URL of `queue` from `<QUEUE>_QUEUE_URL`, if set. */
export function queueUrl(queue: string, env: NodeJS.ProcessEnv = process.env): string | undefined {
  const value = env[queueUrlSetting(queue)]?.trim();
  return value === undefined || value === '' ? undefined : value;
}

/** Every queue a routing rule targets, once each, in rule order. */
export function queueTargets(router: Router): string[] {
  return [...new Set(router.rules.flatMap((r) => r.targets.flatMap((t) => (t.type === 'sqs' ? [t.queue] : []))))];
}

/** One problem per targeted queue without its URL setting. Messages name the setting, never a value. */
export function checkQueueTargets(router: Router, env: NodeJS.ProcessEnv = process.env): string[] {
  return queueTargets(router)
    .filter((queue) => queueUrl(queue, env) === undefined)
    .map((queue) => `${queueUrlSetting(queue)} is required: a routing rule targets the ${queue} queue`);
}

const text = (value: unknown): string | undefined => (typeof value === 'string' ? value : undefined);

const errorCode = (error: unknown): string => (error instanceof Error ? error.name : 'Error');

export class QueueForwarder {
  readonly #options: ForwarderOptions;
  readonly #setTimer: (fn: () => void, ms: number) => void;
  readonly #inFlight = new Set<Promise<unknown>>();

  constructor(options: ForwarderOptions) {
    this.#options = options;
    this.#setTimer = options.setTimer ?? ((fn, ms) => void setTimeout(fn, ms));
  }

  /** Starts one independent send per queue of `entry`. Returns at once. */
  forward(entry: RoutedEntry): void {
    if (entry.queues.length === 0) {
      return;
    }
    const body = JSON.stringify(toLambdaEvent(entry, this.#options.region));
    const fields: ForwardFields = {
      busEventId: entry.busEventId,
      eventId: text(entry.detail.eventId),
      detailType: entry.detailType,
      correlationId: text(entry.detail.correlationId),
    };
    for (const queue of entry.queues) {
      this.#track(this.#attempt(queue, body, fields, 1));
    }
  }

  /**
   * Sends one prepared body to `queue` once, without retries (the local schedule run answers 503
   * instead). Throws when the queue is unknown or the send fails.
   */
  async sendOnce(queue: string, body: string): Promise<void> {
    await this.#options.sender.send(new SendMessageCommand({ QueueUrl: this.#url(queue), MessageBody: body }));
  }

  /** Sends one prepared body to `queue`, retried like a forwarded entry. Returns at once. */
  send(queue: string, body: string, fields: ForwardFields): void {
    this.#track(this.#attempt(queue, body, fields, 1));
  }

  /** Resolves when no send is running. Scheduled retries that haven't started don't count. */
  async idle(): Promise<void> {
    while (this.#inFlight.size > 0) {
      await Promise.allSettled([...this.#inFlight]);
    }
  }

  #url(queue: string): string {
    const url = this.#options.queueUrls.get(queue);
    if (url === undefined) {
      throw Object.assign(new Error(`No URL is set for the ${queue} queue`), { name: 'UnknownQueue' });
    }
    return url;
  }

  #track(promise: Promise<unknown>): void {
    this.#inFlight.add(promise);
    void promise.finally(() => this.#inFlight.delete(promise));
  }

  async #attempt(queue: string, body: string, fields: ForwardFields, attempt: number): Promise<void> {
    const logged = { queue, ...fields, attempt };
    try {
      await this.sendOnce(queue, body);
      log('Information', 'queues', `Forwarded ${fields.detailType} to ${queue}`, { eventName: 'event_forwarded', ...logged });
    } catch (error) {
      const final = attempt > this.#options.retryAttempts;
      log('Warning', 'queues', `Forwarding ${fields.detailType} to ${queue} failed`, {
        eventName: 'event_forward_failed',
        ...logged,
        errorCode: errorCode(error),
        final,
      });
      if (!final) {
        const delayMs = this.#options.retryBaseDelayMs * 2 ** (attempt - 1);
        this.#setTimer(() => this.#track(this.#attempt(queue, body, fields, attempt + 1)), delayMs);
      }
    }
  }
}
