// Envelope and schema checks for incoming events (FR-008, specs/004-event-pipeline-streaks
// research R4). The schemas are the repository's contracts, imported as JSON so a bundler can
// inline them in slice 9. Problems name a path and a rule, never a value from the event.
import { Ajv2020, type ErrorObject, type ValidateFunction } from 'ajv/dist/2020.js';
import ajvFormats from 'ajv-formats';
import envelopeSchema from '../../../../contracts/events/envelope.schema.json' with { type: 'json' };

/** The platform envelope (contracts/events/envelope.schema.json). */
export interface Envelope<TData = unknown> {
  eventId: string;
  schemaVersion: number;
  occurredAt: string;
  correlationId: string;
  traceparent?: string;
  data: TData;
}

/** A checked incoming event: the envelope plus where it came from. */
export interface IncomingEvent<TData = unknown> extends Envelope<TData> {
  source: string;
  detailType: string;
  /** The bus's own event ID (the EventBridge event `id`). */
  busEventId: string;
}

/** An event schema from contracts/events, with its x- keywords. */
export type EventSchema = Record<string, unknown> & { $id?: string };

/** One kind of event a consumer handles, or publishes. */
export interface EventKind {
  source: string;
  detailType: string;
  schemaVersion: number;
  /** The schema for the envelope's `data`. */
  schema: EventSchema;
}

export type CheckResult<TData> =
  | { ok: true; event: IncomingEvent<TData> }
  | {
      ok: false;
      problem: string;
      /** What could be read from the event, for the log entry. */
      eventId?: string;
      source?: string;
      detailType?: string;
      correlationId?: string;
    };

const ajv = new Ajv2020({ allErrors: false, strict: true });
ajvFormats.default(ajv);
// The event schemas carry their source, detail-type and version as annotations.
for (const keyword of ['x-source', 'x-detail-type', 'x-schema-version']) {
  ajv.addKeyword(keyword);
}

const compiled = new Map<string, ValidateFunction>();

function validatorFor(schema: EventSchema): ValidateFunction {
  const key = typeof schema.$id === 'string' ? schema.$id : JSON.stringify(schema);
  let validate = compiled.get(key);
  if (!validate) {
    validate = ajv.compile(schema);
    compiled.set(key, validate);
  }
  return validate;
}

function describe(prefix: string, errors: ErrorObject[] | null | undefined): string {
  const first = errors?.[0];
  if (!first) {
    return `${prefix} is invalid`;
  }
  const path = `${prefix}${first.instancePath}`;
  const extra =
    first.keyword === 'additionalProperties' ? ` "${String(first.params.additionalProperty)}"` : '';
  return `${path} ${first.message ?? 'is invalid'}${extra}`;
}

const isObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null && !Array.isArray(value);

const text = (value: unknown): string | undefined => (typeof value === 'string' ? value : undefined);

/** The problems in `envelope` against the envelope schema and `schema` for its `data`. Empty when valid. */
export function validateEnvelope(envelope: unknown, schema: EventSchema): string[] {
  const validateEnvelopeSchema = validatorFor(envelopeSchema as EventSchema);
  if (!validateEnvelopeSchema(envelope)) {
    return [describe('/detail', validateEnvelopeSchema.errors)];
  }
  const validateData = validatorFor(schema);
  if (!validateData((envelope as Envelope).data)) {
    return [describe('/detail/data', validateData.errors)];
  }
  return [];
}

/**
 * Checks a published envelope against its contract: the envelope schema, the event schema, and the
 * schema's `x-source`, `x-detail-type` and `x-schema-version`. Returns the problems; empty when it
 * matches. Tests use it on every captured event (FR-027).
 */
export function validateEvent(source: string, detailType: string, envelope: unknown, schema: EventSchema): string[] {
  const problems: string[] = [];
  if (schema['x-source'] !== source) {
    problems.push(`source ${source} is not the schema's x-source`);
  }
  if (schema['x-detail-type'] !== detailType) {
    problems.push(`detail-type ${detailType} is not the schema's x-detail-type`);
  }
  if (isObject(envelope) && envelope.schemaVersion !== schema['x-schema-version']) {
    problems.push(`schemaVersion is not the schema's x-schema-version`);
  }
  return [...problems, ...validateEnvelope(envelope, schema)];
}

/**
 * Returns a checker for EventBridge-shaped events that accepts exactly `accepts`. An event that
 * fails any check is reported with the first problem.
 */
export function createEventChecker<TData>(accepts: readonly EventKind[]): (event: unknown) => CheckResult<TData> {
  return (event) => {
    if (!isObject(event)) {
      return { ok: false, problem: '(root) is not an EventBridge event' };
    }
    const source = text(event.source);
    const detailType = text(event['detail-type']);
    const busEventId = text(event.id);
    const detail = event.detail;
    const known = {
      source,
      detailType,
      eventId: isObject(detail) ? text(detail.eventId) : undefined,
      correlationId: isObject(detail) ? text(detail.correlationId) : undefined,
    };
    if (source === undefined || detailType === undefined || busEventId === undefined || !isObject(detail)) {
      return { ok: false, problem: '(root) is not an EventBridge event', ...known };
    }

    const kinds = accepts.filter((k) => k.source === source && k.detailType === detailType);
    if (kinds.length === 0) {
      return { ok: false, problem: `${source} ${detailType} is not accepted by this consumer`, ...known };
    }
    const kind = kinds.find((k) => k.schemaVersion === detail.schemaVersion);
    if (!kind) {
      return { ok: false, problem: '/detail/schemaVersion is not a supported version', ...known };
    }

    const problems = validateEnvelope(detail, kind.schema);
    if (problems.length > 0) {
      return { ok: false, problem: problems[0] as string, ...known };
    }

    const envelope = detail as unknown as Envelope<TData>;
    return { ok: true, event: { ...envelope, source, detailType, busEventId } };
  };
}
