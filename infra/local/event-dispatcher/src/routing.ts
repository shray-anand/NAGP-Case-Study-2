// Routing rules for the teampulse bus (data-model.md section 6 RoutingRule). The same file is read
// by the CDK app. Rules match on Source and DetailType only (system design D4).
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { Ajv2020, type ErrorObject } from 'ajv/dist/2020.js';
import ajvFormats from 'ajv-formats';

export type Target = { type: 'lambda'; function: string } | { type: 'sqs'; queue: string };

export interface RoutingRule {
  name: string;
  source: string;
  detailType: string;
  targets: Target[];
}

export interface Router {
  readonly rules: readonly RoutingRule[];
  /** The rules whose source and detailType equal the event's. Nothing else is compared. */
  match(source: string, detailType: string): RoutingRule[];
}

/** The routing file is invalid. `problems` lists every violation found. */
export class RoutingFileError extends Error {
  readonly problems: readonly string[];

  constructor(file: string, problems: readonly string[]) {
    super(`Invalid routing file ${file}:\n  - ${problems.join('\n  - ')}`);
    this.name = 'RoutingFileError';
    this.problems = problems;
  }
}

export const DEFAULT_ROUTING_FILE = '/app/contracts/events/routing.json';

function newAjv(): Ajv2020 {
  const ajv = new Ajv2020({ allErrors: true, strict: true });
  ajvFormats.default(ajv);
  return ajv;
}

function describe(errors: ErrorObject[] | null | undefined): string[] {
  return (errors ?? []).map((e) => {
    const where = e.instancePath === '' ? '(root)' : e.instancePath;
    const extra = e.keyword === 'additionalProperties' ? ` "${String(e.params.additionalProperty)}"` : '';
    return `${where} ${e.message ?? 'is invalid'}${extra}`;
  });
}

function readJson(file: string): unknown {
  try {
    return JSON.parse(readFileSync(file, 'utf8')) as unknown;
  } catch (error) {
    throw new RoutingFileError(file, [error instanceof Error ? error.message : String(error)]);
  }
}

export function createRouter(rules: readonly RoutingRule[]): Router {
  return {
    rules,
    match: (source, detailType) => rules.filter((r) => r.source === source && r.detailType === detailType),
  };
}

/**
 * Loads and validates the routing file against `routing.schema.json` (next to it), then checks
 * that rule names are unique. Throws RoutingFileError listing every problem.
 */
export function loadRouting(file: string): Router {
  const content = readJson(file);
  const schema = readJson(join(dirname(file), 'routing.schema.json')) as Record<string, unknown>;

  const ajv = newAjv();
  const validate = ajv.compile(schema);
  if (!validate(content)) {
    throw new RoutingFileError(file, describe(validate.errors));
  }

  const rules = (content as { rules: RoutingRule[] }).rules;
  const seen = new Set<string>();
  const duplicates = new Set<string>();
  for (const rule of rules) {
    if (seen.has(rule.name)) {
      duplicates.add(rule.name);
    }
    seen.add(rule.name);
  }
  if (duplicates.size > 0) {
    throw new RoutingFileError(file, [...duplicates].map((name) => `duplicate rule name "${name}"`));
  }

  return createRouter(rules);
}

/** A validator for `envelope.schema.json` (data-model.md section 5). Returns the problems found. */
export function loadEnvelopeValidator(schemaFile: string): (envelope: unknown) => string[] {
  const validate = newAjv().compile(readJson(schemaFile) as Record<string, unknown>);
  return (envelope) => (validate(envelope) ? [] : describe(validate.errors));
}
