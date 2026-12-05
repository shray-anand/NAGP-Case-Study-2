// A small checker for the event schemas in contracts/events (specs/005-challenges-leaderboards-badges
// tasks T043, T065, T080). It covers exactly the keywords those `data` schemas use: type (string,
// integer), required, additionalProperties false, enum, format uuid and date, pattern, minimum and
// maximum. The smoke image has no schema library, and the processors' own tests check the full schemas
// with ajv; this keeps the stack check honest without a new dependency (research R1).
// checkJson, below, covers the notification entry schema in contracts/notifications the same way
// (specs/007-notifications-reminders tasks T032).
import { existsSync, readFileSync } from 'node:fs';

interface PropertySchema {
  type?: string;
  enum?: unknown[];
  format?: string;
  pattern?: string;
  minimum?: number;
  maximum?: number;
}

interface DataSchema {
  'x-source': string;
  'x-detail-type': string;
  'x-schema-version': number;
  required: string[];
  additionalProperties: boolean;
  properties: Record<string, PropertySchema>;
}

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const DATE = /^\d{4}-\d{2}-\d{2}$/;

/** The schema folder: copied next to src/ in the image, or the repository's contracts/events. */
function schemaFolder(): URL {
  for (const candidate of ['../contracts/events/', '../../../../contracts/events/']) {
    const url = new URL(candidate, import.meta.url);
    if (existsSync(url)) {
      return url;
    }
  }
  throw new Error('contracts/events not found next to the smoke checks');
}

/** Loads `contracts/events/<name>.schema.json`. */
export function loadSchema(name: string): DataSchema {
  return JSON.parse(readFileSync(new URL(`${name}.schema.json`, schemaFolder()), 'utf8')) as DataSchema;
}

/** The problems with one received event against `schema`; empty when it matches. */
export function checkEvent(
  schema: DataSchema,
  event: { source: string; detailType: string; detail: { schemaVersion: number; data: Record<string, unknown> } },
): string[] {
  const problems: string[] = [];
  if (event.source !== schema['x-source']) problems.push(`source ${event.source}`);
  if (event.detailType !== schema['x-detail-type']) problems.push(`detail-type ${event.detailType}`);
  if (event.detail.schemaVersion !== schema['x-schema-version']) problems.push(`schemaVersion ${event.detail.schemaVersion}`);
  const data = event.detail.data;
  for (const field of schema.required) {
    if (!(field in data)) problems.push(`data.${field} is missing`);
  }
  for (const [field, value] of Object.entries(data)) {
    const rule = schema.properties[field];
    if (!rule) {
      if (schema.additionalProperties === false) problems.push(`data.${field} is not allowed`);
      continue;
    }
    if (rule.type === 'string' && typeof value !== 'string') problems.push(`data.${field} is not a string`);
    if (rule.type === 'integer' && !Number.isInteger(value)) problems.push(`data.${field} is not an integer`);
    if (rule.enum && !rule.enum.includes(value)) problems.push(`data.${field} is not one of the enum`);
    if (rule.format === 'uuid' && !UUID.test(String(value))) problems.push(`data.${field} is not a uuid`);
    if (rule.format === 'date' && !DATE.test(String(value))) problems.push(`data.${field} is not a date`);
    if (rule.pattern && !new RegExp(rule.pattern).test(String(value))) problems.push(`data.${field} doesn't match its pattern`);
    if (rule.minimum !== undefined && typeof value === 'number' && value < rule.minimum) problems.push(`data.${field} is below its minimum`);
    if (rule.maximum !== undefined && typeof value === 'number' && value > rule.maximum) problems.push(`data.${field} is above its maximum`);
  }
  return problems;
}

/** A JSON Schema node, as far as checkJson reads it. */
export interface JsonSchema {
  type?: 'object' | 'array' | 'string' | 'integer' | 'number' | 'boolean';
  const?: unknown;
  enum?: unknown[];
  format?: string;
  pattern?: string;
  minimum?: number;
  maximum?: number;
  maxLength?: number;
  minItems?: number;
  required?: string[];
  additionalProperties?: boolean;
  properties?: Record<string, JsonSchema>;
  items?: JsonSchema;
  oneOf?: JsonSchema[];
  $ref?: string;
  $defs?: Record<string, JsonSchema>;
}

const DATE_TIME = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})$/;

/** Loads a schema from the repository's (or the image's) `contracts/` folder, for example `notifications/notification-entry`. */
export function loadContractSchema(path: string): JsonSchema {
  return JSON.parse(readFileSync(new URL(`../${path}.schema.json`, schemaFolder()), 'utf8')) as JsonSchema;
}

/**
 * The problems with `value` against `schema`; empty when it matches. Covers the keywords the
 * notification entry schema uses (specs/007-notifications-reminders tasks T032): type, const, enum,
 * format (uuid, date, date-time), pattern, minimum, maximum, maxLength, minItems, required,
 * additionalProperties false, properties, items, oneOf and local `$ref`s into `$defs`.
 */
export function checkJson(schema: JsonSchema, value: unknown, root: JsonSchema = schema, at = ''): string[] {
  if (schema.$ref !== undefined) {
    const name = /^#\/\$defs\/(.+)$/.exec(schema.$ref)?.[1];
    const target = name === undefined ? undefined : root.$defs?.[name];
    return target === undefined ? [`${at || '(root)'}: unresolved ${schema.$ref}`] : checkJson(target, value, root, at);
  }
  const where = at || '(root)';
  const problems: string[] = [];
  const isObject = typeof value === 'object' && value !== null && !Array.isArray(value);
  switch (schema.type) {
    case 'object':
      if (!isObject) return [`${where} is not an object`];
      break;
    case 'array':
      if (!Array.isArray(value)) return [`${where} is not an array`];
      break;
    case 'string':
      if (typeof value !== 'string') return [`${where} is not a string`];
      break;
    case 'integer':
      if (!Number.isInteger(value)) return [`${where} is not an integer`];
      break;
    case 'number':
      if (typeof value !== 'number') return [`${where} is not a number`];
      break;
    case 'boolean':
      if (typeof value !== 'boolean') return [`${where} is not a boolean`];
      break;
  }
  if ('const' in schema && value !== schema.const) problems.push(`${where} is not ${JSON.stringify(schema.const)}`);
  if (schema.enum && !schema.enum.includes(value)) problems.push(`${where} is not one of the enum`);
  if (typeof value === 'string') {
    if (schema.format === 'uuid' && !UUID.test(value)) problems.push(`${where} is not a uuid`);
    if (schema.format === 'date' && !DATE.test(value)) problems.push(`${where} is not a date`);
    if (schema.format === 'date-time' && !DATE_TIME.test(value)) problems.push(`${where} is not a date-time`);
    if (schema.pattern !== undefined && !new RegExp(schema.pattern, 'u').test(value)) problems.push(`${where} doesn't match its pattern`);
    if (schema.maxLength !== undefined && [...value].length > schema.maxLength) problems.push(`${where} is too long`);
  }
  if (typeof value === 'number') {
    if (schema.minimum !== undefined && value < schema.minimum) problems.push(`${where} is below its minimum`);
    if (schema.maximum !== undefined && value > schema.maximum) problems.push(`${where} is above its maximum`);
  }
  if (Array.isArray(value)) {
    if (schema.minItems !== undefined && value.length < schema.minItems) problems.push(`${where} has too few items`);
    if (schema.items) value.forEach((item, i) => problems.push(...checkJson(schema.items!, item, root, `${at}[${i}]`)));
  }
  if (isObject) {
    const object = value as Record<string, unknown>;
    for (const field of schema.required ?? []) {
      if (!(field in object)) problems.push(`${at}.${field} is missing`);
    }
    for (const [field, item] of Object.entries(object)) {
      const rule = schema.properties?.[field];
      if (rule) {
        problems.push(...checkJson(rule, item, root, `${at}.${field}`));
      } else if (schema.additionalProperties === false) {
        problems.push(`${at}.${field} is not allowed`);
      }
    }
  }
  if (schema.oneOf) {
    const matching = schema.oneOf.filter((branch) => checkJson(branch, value, root, at).length === 0).length;
    if (matching !== 1) problems.push(`${where} matches ${matching} of oneOf's ${schema.oneOf.length} branches, not exactly 1`);
  }
  return problems;
}
