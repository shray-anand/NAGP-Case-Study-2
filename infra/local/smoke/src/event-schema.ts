// A small checker for the event schemas in contracts/events (specs/005-challenges-leaderboards-badges
// tasks T043, T065, T080). It covers exactly the keywords those `data` schemas use: type (string,
// integer), required, additionalProperties false, enum, format uuid and date, pattern, minimum and
// maximum. The smoke image has no schema library, and the processors' own tests check the full schemas
// with ajv; this keeps the stack check honest without a new dependency (research R1).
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
