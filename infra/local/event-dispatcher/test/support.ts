// Shared helpers for the delivery tests (specs/004-event-pipeline-streaks tasks T008, T047).
import { randomUUID } from 'node:crypto';
import type { DeadLetterReason } from '@teampulse/lambda-shared';
import { Deliverer, type AcceptedEntry, type DeliveryOptions } from '../src/delivery.ts';
import type { LambdaHandler } from '../src/functions.ts';

/** A clock whose timers run only when advanced. */
export class FakeClock {
  #now = 1_000_000;
  #timers: Array<{ at: number; fn: () => void }> = [];

  now = (): number => this.#now;

  setTimer = (fn: () => void, ms: number): void => {
    this.#timers.push({ at: this.#now + ms, fn });
  };

  get pending(): number[] {
    return this.#timers.map((t) => t.at - this.#now);
  }

  /** Moves time forward, running every timer that falls due. */
  advance(ms: number): void {
    this.#now += ms;
    const due = this.#timers.filter((t) => t.at <= this.#now).sort((a, b) => a.at - b.at);
    this.#timers = this.#timers.filter((t) => t.at > this.#now);
    for (const timer of due) {
      timer.fn();
    }
  }
}

export interface DeadLetterCall {
  functionName: string;
  event: Record<string, unknown>;
  reason: DeadLetterReason;
}

export function deliverer(
  handlers: Record<string, LambdaHandler>,
  overrides: Partial<DeliveryOptions> = {},
): { deliverer: Deliverer; clock: FakeClock; deadLetters: DeadLetterCall[] } {
  const clock = new FakeClock();
  const deadLetters: DeadLetterCall[] = [];
  const d = new Deliverer({
    handlers: new Map(Object.entries(handlers)),
    retryAttempts: 2,
    retryBaseDelayMs: 2000,
    invokeTimeoutMs: 10000,
    region: 'us-east-1',
    deadLetter: async (functionName, event, reason) => {
      deadLetters.push({ functionName, event: event as Record<string, unknown>, reason });
    },
    setTimer: clock.setTimer,
    now: clock.now,
    ...overrides,
  });
  return { deliverer: d, clock, deadLetters };
}

export function accepted(functions: string[] = ['streak-processor'], detail: Record<string, unknown> = {}): AcceptedEntry {
  return {
    busEventId: randomUUID(),
    source: 'teampulse.tracking',
    detailType: 'ActivityLogged',
    detail: {
      eventId: randomUUID(),
      schemaVersion: 1,
      occurredAt: '2026-11-30T10:00:00Z',
      correlationId: 'corr-1',
      data: { secretWellnessDetail: 'should-never-be-logged' },
      ...detail,
    },
    time: new Date('2026-11-30T10:00:01.234Z'),
    functions,
  };
}
