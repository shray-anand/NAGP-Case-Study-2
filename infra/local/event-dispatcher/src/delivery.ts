// In-process delivery to Lambda targets, mirroring EventBridge → Lambda asynchronous invocation
// (specs/004-event-pipeline-streaks contracts/dispatcher-delivery.md, research R2 and R3).
// - The handler gets the EventBridge-shaped event, after PutEvents has been answered.
// - Every delivery is independent: no delivery waits for another, and PutEvents waits for none.
// - A failed attempt is retried after base × 2^(attempt−1). When the retries run out, the event is
//   sent to the function's dead-letter queue in Lambda's DLQ format (data-model.md section 7).
// Pending retries live in memory: a restart loses them (a documented local limitation).
import { randomUUID } from 'node:crypto';
import { SpanKind } from '@opentelemetry/api';
import { startWorkSpan, type DeadLetterReason } from '@teampulse/lambda-shared';
import type { LambdaContext, LambdaHandler } from './functions.ts';
import { log } from './log.ts';

/** An entry PutEvents accepted, with the Lambda targets its rules matched. */
export interface AcceptedEntry {
  /** The EventId returned to the publisher; the Lambda event's `id`. */
  busEventId: string;
  source: string;
  detailType: string;
  detail: Record<string, unknown>;
  time: Date;
  /** The Lambda functions to deliver to. */
  functions: string[];
}

export interface DeliveryOptions {
  handlers: ReadonlyMap<string, LambdaHandler>;
  retryAttempts: number;
  retryBaseDelayMs: number;
  invokeTimeoutMs: number;
  region: string;
  /**
   * How many invocations may run at once, like a Lambda function's reserved concurrency. Later
   * deliveries wait for a free slot, and their timeout starts only when they run. Unlimited when unset.
   */
  maxConcurrency?: number;
  /** Sends a dead-lettered event to the function's queue. */
  deadLetter(functionName: string, event: unknown, reason: DeadLetterReason): Promise<void>;
  /** Schedules a retry. Tests inject a fake clock. */
  setTimer?(fn: () => void, ms: number): void;
  now?(): number;
}

/** A delivery attempt failed. `code` is the dead-letter `ErrorCode`. */
class AttemptFailure extends Error {
  readonly code: string;

  constructor(code: string, message: string) {
    super(message);
    this.code = code;
  }
}

/** The event a Lambda target receives from EventBridge (data-model.md section 7 `Delivery.event`). */
export function toLambdaEvent(entry: AcceptedEntry, region: string): Record<string, unknown> {
  return {
    version: '0',
    id: entry.busEventId,
    'detail-type': entry.detailType,
    source: entry.source,
    account: '000000000000',
    time: entry.time.toISOString().replace(/\.\d{3}Z$/, 'Z'),
    region,
    resources: [],
    detail: entry.detail,
  };
}

const text = (value: unknown): string | undefined => (typeof value === 'string' ? value : undefined);

function describeError(error: unknown): string {
  if (error instanceof Error) {
    return `${error.name}: ${error.message}`;
  }
  return String(error);
}

export class Deliverer {
  readonly #options: DeliveryOptions;
  readonly #inFlight = new Set<Promise<void>>();
  readonly #setTimer: (fn: () => void, ms: number) => void;
  readonly #now: () => number;
  readonly #maxConcurrency: number;
  #running = 0;
  readonly #waiting: Array<() => void> = [];

  constructor(options: DeliveryOptions) {
    this.#maxConcurrency = options.maxConcurrency ?? Number.POSITIVE_INFINITY;
    this.#options = options;
    this.#setTimer = options.setTimer ?? ((fn, ms) => void setTimeout(fn, ms));
    this.#now = options.now ?? Date.now;
  }

  /** Starts one independent delivery per target function. Returns at once. */
  deliver(entry: AcceptedEntry): void {
    const event = toLambdaEvent(entry, this.#options.region);
    for (const functionName of entry.functions) {
      this.#track(this.#attempt(functionName, entry, event, 1));
    }
  }

  /** Resolves when no attempt is running. Scheduled retries that haven't started don't count. */
  async idle(): Promise<void> {
    while (this.#inFlight.size > 0) {
      await Promise.allSettled([...this.#inFlight]);
    }
  }

  #track(promise: Promise<void>): void {
    this.#inFlight.add(promise);
    void promise.finally(() => this.#inFlight.delete(promise));
  }

  /** Waits for a free invocation slot. */
  async #acquire(): Promise<void> {
    if (this.#running < this.#maxConcurrency) {
      this.#running++;
      return;
    }
    // The releasing invocation hands its slot over, so #running stays the same.
    await new Promise<void>((resolve) => this.#waiting.push(resolve));
  }

  /** Frees a slot, handing it to the longest-waiting invocation if there is one. */
  #release(): void {
    const next = this.#waiting.shift();
    if (next) {
      next();
    } else {
      this.#running--;
    }
  }

  async #invoke(handler: LambdaHandler, functionName: string, event: unknown): Promise<void> {
    // Like Lambda's concurrency limit: wait for a slot, and only then start the clock. A handler
    // abandoned at its timeout releases its slot, although it may still be finishing (it can't be
    // stopped in-process); its repeat detection makes that harmless.
    await this.#acquire();
    const deadline = this.#now() + this.#options.invokeTimeoutMs;
    const context: LambdaContext = {
      functionName,
      awsRequestId: randomUUID(),
      getRemainingTimeInMillis: () => Math.max(0, deadline - this.#now()),
    };
    let timer: ReturnType<typeof setTimeout> | undefined;
    const timeout = new Promise<never>((_, reject) => {
      timer = setTimeout(
        () => reject(new AttemptFailure('Timeout', `Task timed out after ${this.#options.invokeTimeoutMs} ms`)),
        this.#options.invokeTimeoutMs,
      );
    });
    try {
      await Promise.race([handler(event, context), timeout]);
    } catch (error) {
      if (error instanceof AttemptFailure) {
        throw error;
      }
      // Lambda reports a function error with status 200 and the error in the payload.
      throw new AttemptFailure('200', describeError(error));
    } finally {
      clearTimeout(timer);
      this.#release();
    }
  }

  async #attempt(functionName: string, entry: AcceptedEntry, event: Record<string, unknown>, attempt: number): Promise<void> {
    const fields = {
      function: functionName,
      busEventId: entry.busEventId,
      eventId: text(entry.detail.eventId),
      detailType: entry.detailType,
      correlationId: text(entry.detail.correlationId),
      attempt,
    };
    const handler = this.#options.handlers.get(functionName);
    const span = startWorkSpan(
      'event-dispatcher',
      `deliver ${entry.detailType}`,
      text(entry.detail.traceparent),
      {
        'messaging.system': 'aws_eventbridge',
        'messaging.operation.type': 'send',
        'messaging.destination.name': functionName,
        'messaging.message.id': entry.busEventId,
        'teampulse.attempt': attempt,
      },
      SpanKind.PRODUCER,
    );
    const started = this.#now();
    try {
      if (!handler) {
        throw new AttemptFailure('200', `No handler is registered for ${functionName}`);
      }
      await span.run(() => this.#invoke(handler, functionName, event));
      span.end();
      log('Information', 'delivery', `Delivered ${entry.detailType} to ${functionName}`, {
        eventName: 'event_delivered',
        ...fields,
        durationMs: this.#now() - started,
      });
    } catch (error) {
      span.end(error);
      const failure = error instanceof AttemptFailure ? error : new AttemptFailure('200', describeError(error));
      log('Warning', 'delivery', `Delivery of ${entry.detailType} to ${functionName} failed`, {
        eventName: 'event_delivery_failed',
        ...fields,
        errorCode: failure.code,
        durationMs: this.#now() - started,
      });

      if (attempt <= this.#options.retryAttempts) {
        const delayMs = this.#options.retryBaseDelayMs * 2 ** (attempt - 1);
        log('Information', 'delivery', `Retrying ${entry.detailType} for ${functionName} in ${delayMs} ms`, {
          eventName: 'event_retry_scheduled',
          function: functionName,
          eventId: fields.eventId,
          correlationId: fields.correlationId,
          attempt: attempt + 1,
          delayMs,
        });
        this.#setTimer(() => this.#track(this.#attempt(functionName, entry, event, attempt + 1)), delayMs);
        return;
      }

      await this.#deadLetter(functionName, entry, event, failure, fields);
    }
  }

  async #deadLetter(
    functionName: string,
    entry: AcceptedEntry,
    event: Record<string, unknown>,
    failure: AttemptFailure,
    fields: { eventId: string | undefined; correlationId: string | undefined },
  ): Promise<void> {
    try {
      await this.#options.deadLetter(functionName, event, {
        requestId: randomUUID(),
        errorCode: failure.code,
        errorMessage: failure.message,
      });
      log('Warning', 'delivery', `Dead-lettered ${entry.detailType} for ${functionName}`, {
        eventName: 'event_dead_lettered',
        function: functionName,
        eventId: fields.eventId,
        detailType: entry.detailType,
        correlationId: fields.correlationId,
        errorCode: failure.code,
      });
    } catch (error) {
      log('Error', 'delivery', `Sending ${entry.detailType} to the dead-letter queue of ${functionName} failed`, {
        eventName: 'dead_letter_send_failed',
        function: functionName,
        eventId: fields.eventId,
        errorCode: error instanceof Error ? error.name : 'Error',
      });
    }
  }
}
