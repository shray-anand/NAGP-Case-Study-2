// GET /_local/events: the newest accepted entries, for the smoke checks
// (specs/003-habits-activity-logging contracts/dispatcher-local-events.md, research R17).
// Local stand-in only: EventBridge has no equivalent, and no service calls it.

export const RECENT_EVENTS_CAPACITY = 500;
const DEFAULT_LIMIT = 100;

export interface RecentEvent {
  receivedAt: string;
  eventBusEventId: string;
  source: string;
  detailType: string;
  rules: string[];
  detail: Record<string, unknown>;
}

export interface RecentEventsResponse {
  status: number;
  body: unknown;
}

/** An in-memory ring buffer of the newest accepted entries. Lost when the dispatcher restarts. */
export class RecentEvents {
  readonly #capacity: number;
  readonly #clock: () => Date;
  readonly #entries: RecentEvent[] = [];

  constructor(capacity = RECENT_EVENTS_CAPACITY, clock: () => Date = () => new Date()) {
    this.#capacity = capacity;
    this.#clock = clock;
  }

  /** Records one accepted entry, dropping the oldest once the buffer is full. */
  record(entry: Omit<RecentEvent, 'receivedAt'>): void {
    this.#entries.push({ receivedAt: this.#clock().toISOString(), ...entry });
    if (this.#entries.length > this.#capacity) {
      this.#entries.splice(0, this.#entries.length - this.#capacity);
    }
  }

  /** The matching entries, newest first. Reading changes nothing. */
  list(filter: { correlationId?: string; detailType?: string; limit: number }): RecentEvent[] {
    const matches: RecentEvent[] = [];
    for (let i = this.#entries.length - 1; i >= 0 && matches.length < filter.limit; i--) {
      const event = this.#entries[i];
      if (event === undefined) {
        continue;
      }
      if (filter.detailType !== undefined && event.detailType !== filter.detailType) {
        continue;
      }
      if (filter.correlationId !== undefined && event.detail.correlationId !== filter.correlationId) {
        continue;
      }
      matches.push(event);
    }
    return matches;
  }
}

const badRequest = (message: string): RecentEventsResponse => ({ status: 400, body: { message } });

/** Handles the query string of GET /_local/events. */
export function handleRecentEvents(query: URLSearchParams, store: RecentEvents): RecentEventsResponse {
  let limit = DEFAULT_LIMIT;
  const rawLimit = query.get('limit');
  if (rawLimit !== null) {
    if (!/^\d+$/.test(rawLimit) || Number(rawLimit) < 1 || Number(rawLimit) > RECENT_EVENTS_CAPACITY) {
      return badRequest(`limit must be an integer from 1 to ${RECENT_EVENTS_CAPACITY}.`);
    }
    limit = Number(rawLimit);
  }

  const correlationId = query.get('correlationId') ?? undefined;
  if (correlationId === '') {
    return badRequest('correlationId must not be empty.');
  }
  const detailType = query.get('detailType') ?? undefined;
  if (detailType === '') {
    return badRequest('detailType must not be empty.');
  }

  return { status: 200, body: { events: store.list({ correlationId, detailType, limit }) } };
}
