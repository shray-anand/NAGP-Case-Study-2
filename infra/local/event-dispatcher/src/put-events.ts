// The PutEvents subset (contracts/event-dispatcher-putevents.md, data-model.md section 7
// PublishEntry). Each accepted entry is returned with the Lambda targets and the queues its rules
// matched; the server delivers and forwards them after answering (specs/004-event-pipeline-streaks
// research R2, specs/007-notifications-reminders research R12).
import { randomUUID } from 'node:crypto';
import { log } from './log.ts';
import type { RoutedEntry } from './queues.ts';
import type { RecentEvents } from './recent-events.ts';
import type { Router } from './routing.ts';

export const PUT_EVENTS_TARGET = 'AWSEvents.PutEvents';
const MAX_ENTRIES = 10;
const MAX_ENTRY_BYTES = 256 * 1024;
const BUS_NAME = 'teampulse';

export interface PutEventsResponse {
  status: number;
  body: unknown;
  /** The accepted entries that matched at least one Lambda or queue target. Not part of the HTTP body. */
  accepted?: RoutedEntry[];
}

type EntryResult = { EventId: string } | { ErrorCode: string; ErrorMessage: string };

class EntryError extends Error {
  readonly code: string;

  constructor(code: string, message: string) {
    super(message);
    this.code = code;
  }
}

const requestError = (type: string, message: string): PutEventsResponse => ({
  status: 400,
  body: { __type: type, message },
});

const isObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value);

function requireString(entry: Record<string, unknown>, field: string, maxLength: number): string {
  const value = entry[field];
  if (typeof value !== 'string' || value.length === 0) {
    throw new EntryError('InvalidArgument', `${field} is required.`);
  }
  if (value.length > maxLength) {
    throw new EntryError('InvalidArgument', `${field} is longer than ${maxLength} characters.`);
  }
  return value;
}

/** Validates one entry and returns its parsed Detail. Throws EntryError on the first problem. */
function validateEntry(entry: unknown): { source: string; detailType: string; detail: Record<string, unknown> } {
  if (!isObject(entry)) {
    throw new EntryError('InvalidArgument', 'Entry is not an object.');
  }
  if (Buffer.byteLength(JSON.stringify(entry), 'utf8') > MAX_ENTRY_BYTES) {
    throw new EntryError('EntryTooLarge', 'Entry is larger than 256 KB.');
  }

  const source = requireString(entry, 'Source', 256);
  const detailType = requireString(entry, 'DetailType', 128);
  const rawDetail = requireString(entry, 'Detail', MAX_ENTRY_BYTES);

  const bus = entry.EventBusName;
  if (bus !== undefined && (typeof bus !== 'string' || !(bus === BUS_NAME || bus.endsWith(`:event-bus/${BUS_NAME}`)))) {
    throw new EntryError('InvalidArgument', `EventBusName must be "${BUS_NAME}".`);
  }

  let detail: unknown;
  try {
    detail = JSON.parse(rawDetail);
  } catch {
    detail = undefined;
  }
  if (!isObject(detail)) {
    throw new EntryError('MalformedDetail', 'Detail is not a JSON object.');
  }

  return { source, detailType, detail };
}

/** Envelope metadata only (data-model.md section 5). The event's `data` is never read. */
function envelopeMetadata(detail: Record<string, unknown>): { envelopeEventId?: string; correlationId?: string } {
  return {
    envelopeEventId: typeof detail.eventId === 'string' ? detail.eventId : undefined,
    correlationId: typeof detail.correlationId === 'string' ? detail.correlationId : undefined,
  };
}

const text = (value: unknown, max: number): string | undefined =>
  typeof value === 'string' ? value.slice(0, max) : undefined;

/**
 * Handles one PutEvents call. Each accepted entry is also recorded in `recent`, when given, with
 * the EventId returned to the publisher and the names of the rules it matched (GET /_local/events).
 */
export function handlePutEvents(
  target: string | undefined,
  rawBody: string,
  router: Router,
  recent?: RecentEvents,
): PutEventsResponse {
  if (target !== PUT_EVENTS_TARGET) {
    return requestError('UnknownOperationException', `Unknown operation ${target ?? '(none)'}.`);
  }

  let request: unknown;
  try {
    request = JSON.parse(rawBody);
  } catch {
    return requestError('SerializationException', 'The request body is not valid JSON.');
  }

  const entries = isObject(request) ? request.Entries : undefined;
  if (!Array.isArray(entries) || entries.length === 0 || entries.length > MAX_ENTRIES) {
    return requestError('ValidationException', `Entries must contain between 1 and ${MAX_ENTRIES} items.`);
  }

  let failed = 0;
  const accepted: RoutedEntry[] = [];
  const results: EntryResult[] = entries.map((entry: unknown) => {
    try {
      const { source, detailType, detail } = validateEntry(entry);
      const matched = router.match(source, detailType);
      const rules = matched.map((r) => r.name);
      const metadata = envelopeMetadata(detail);
      if (rules.length > 0) {
        log('Information', 'routing', `Event ${detailType} from ${source} matched ${rules.length} rule(s)`, {
          eventName: 'event_routed',
          source,
          detailType,
          ...metadata,
          rules,
        });
      } else {
        log('Information', 'routing', `Event ${detailType} from ${source} matched no rule`, {
          eventName: 'event_unrouted',
          source,
          detailType,
          ...metadata,
        });
      }
      const eventId = randomUUID();
      recent?.record({ eventBusEventId: eventId, source, detailType, rules, detail });
      const functions = [
        ...new Set(matched.flatMap((r) => r.targets.flatMap((t) => (t.type === 'lambda' ? [t.function] : [])))),
      ];
      const queues = [...new Set(matched.flatMap((r) => r.targets.flatMap((t) => (t.type === 'sqs' ? [t.queue] : []))))];
      if (functions.length > 0 || queues.length > 0) {
        accepted.push({ busEventId: eventId, source, detailType, detail, time: new Date(), functions, queues });
      }
      return { EventId: eventId };
    } catch (error) {
      if (!(error instanceof EntryError)) {
        throw error;
      }
      failed++;
      const fields = isObject(entry) ? entry : {};
      log('Warning', 'put-events', `Entry rejected: ${error.code}`, {
        eventName: 'event_rejected',
        errorCode: error.code,
        source: text(fields.Source, 256),
        detailType: text(fields.DetailType, 128),
      });
      return { ErrorCode: error.code, ErrorMessage: error.message };
    }
  });

  return { status: 200, body: { FailedEntryCount: failed, Entries: results }, accepted };
}
