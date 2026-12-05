// Reads the files the local stack and the CDK app share: routing.json, schedules.json and tables.json
// (FR-026, FR-029, D33, R9, R10), with the dispatcher's checks, plus the queue values of elasticmq.conf.
import { readFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { FUNCTION_NAMES, QUEUE_NAMES } from './names.ts';

/** The repository root, from which the shared files and the Lambda sources are read (R2). */
export const REPOSITORY_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '../../../..');

/** `contracts/events/routing.json`, the one definition of the bus's rules (FR-026). */
export const ROUTING_FILE = join(REPOSITORY_ROOT, 'contracts/events/routing.json');

/** `contracts/events/schedules.json`, the one definition of the scheduled messages (FR-029, D28). */
export const SCHEDULES_FILE = join(REPOSITORY_ROOT, 'contracts/events/schedules.json');

/** `infra/local/dynamodb/tables.json`, the one definition of the DynamoDB tables (D33). */
export const TABLES_FILE = join(REPOSITORY_ROOT, 'infra/local/dynamodb/tables.json');

/** A routing target: a Lambda consumer or a queue (R10). */
export type RoutingTarget = { type: 'lambda'; function: string } | { type: 'sqs'; queue: string };

/** One rule of `routing.json`: events with this source and detail type go to the targets. */
export interface RoutingRule {
  /** The rule's name, also the deployed rule's name. */
  name: string;
  /** The event source matched. */
  source: string;
  /** The detail type matched. */
  detailType: string;
  /** Where matching events go. */
  targets: RoutingTarget[];
}

/** One entry of `schedules.json`: a daily message to a queue (D28). */
export interface ScheduleEntry {
  /** The schedule's name, also the deployed rule's name. */
  name: string;
  /** A daily cron expression, `cron(<minute> <hour> * * ? *)`. */
  expression: string;
  /** The source written into the message. */
  source: string;
  /** The detail type written into the message. */
  detailType: string;
  /** The schema version written into the message. */
  schemaVersion: number;
  /** The queue the message goes to. */
  target: { type: 'sqs'; queue: string };
}

/** One entry of `tables.json`: a `CreateTable` input plus the time-to-live attribute (R9). */
export interface TableEntry {
  /** The table's name. */
  TableName: string;
  /** The key attributes and their types. */
  AttributeDefinitions: { AttributeName: string; AttributeType: 'S' | 'N' | 'B' }[];
  /** The partition key and the optional sort key. */
  KeySchema: { AttributeName: string; KeyType: 'HASH' | 'RANGE' }[];
  /** Always `PAY_PER_REQUEST` (D33). */
  BillingMode: string;
  /** The attribute DynamoDB expires items by. */
  timeToLiveAttribute?: string;
}

/** Settings of one SQS queue (data-model.md section 9). */
export interface QueueSettings {
  /** The queue's name. */
  name: string;
  /** The visibility timeout, as `elasticmq.conf` sets it. */
  visibilityTimeoutSeconds: number;
  /** The long-polling wait, as `elasticmq.conf` sets it. */
  receiveWaitSeconds: number;
  /** How long messages are kept. Not in `elasticmq.conf`, which keeps them in memory. */
  retentionDays: number;
  /** The redrive, when the queue has one. */
  deadLetter?: { queue: string; maxReceiveCount: number };
}

/** The daily pattern of `schedules.schema.json`. */
export const DAILY_EXPRESSION = /^cron\(([0-9]|[1-5][0-9]) ([0-9]|1[0-9]|2[0-3]) \* \* \? \*\)$/;

/** The queues as `infra/local/elasticmq/elasticmq.conf` declares them, plus their retention. */
export const QUEUE_SETTINGS: Readonly<Record<string, QueueSettings>> = {
  [QUEUE_NAMES.notification]: {
    name: QUEUE_NAMES.notification,
    visibilityTimeoutSeconds: 60,
    receiveWaitSeconds: 20,
    retentionDays: 4,
    deadLetter: { queue: QUEUE_NAMES.notificationDeadLetter, maxReceiveCount: 5 },
  },
  [QUEUE_NAMES.notificationDeadLetter]: deadLetterQueue(QUEUE_NAMES.notificationDeadLetter),
  ...Object.fromEntries(FUNCTION_NAMES.map((fn) => [`${fn}-dlq`, deadLetterQueue(`${fn}-dlq`)])),
};

/** A shared file is invalid; `problems` lists every violation found. */
export class SharedFileError extends Error {
  /** Each problem, one line each. */
  readonly problems: readonly string[];

  /** Names the file and lists the problems. */
  constructor(file: string, problems: readonly string[]) {
    super(`Invalid file ${file}:\n  - ${problems.join('\n  - ')}`);
    this.name = 'SharedFileError';
    this.problems = problems;
  }
}

/** Checks `routing.json`'s content as the dispatcher does: unique names, known targets (FR-026). */
export function parseRouting(content: unknown, file = ROUTING_FILE): RoutingRule[] {
  const rules = (content as { rules?: unknown }).rules;
  if (!Array.isArray(rules)) {
    throw new SharedFileError(file, ['"rules" must be an array']);
  }
  const problems: string[] = [];
  const seen = new Set<string>();
  for (const rule of rules as RoutingRule[]) {
    if (seen.has(rule.name)) {
      problems.push(`duplicate rule name "${rule.name}"`);
    }
    seen.add(rule.name);
    for (const target of rule.targets ?? []) {
      if (target.type === 'lambda' && !(FUNCTION_NAMES as readonly string[]).includes(target.function)) {
        problems.push(`rule "${rule.name}" targets the unknown function "${target.function}"`);
      } else if (target.type === 'sqs' && target.queue !== QUEUE_NAMES.notification) {
        problems.push(`rule "${rule.name}" targets the unknown queue "${target.queue}"`);
      } else if (target.type !== 'lambda' && target.type !== 'sqs') {
        problems.push(`rule "${rule.name}" has a target of unknown type`);
      }
    }
  }
  if (problems.length > 0) {
    throw new SharedFileError(file, problems);
  }
  return rules as RoutingRule[];
}

/** Checks `schedules.json`'s content: unique names, daily expressions, queue targets (D28). */
export function parseSchedules(content: unknown, file = SCHEDULES_FILE): ScheduleEntry[] {
  const schedules = (content as { schedules?: unknown }).schedules;
  if (!Array.isArray(schedules)) {
    throw new SharedFileError(file, ['"schedules" must be an array']);
  }
  const problems: string[] = [];
  const seen = new Set<string>();
  for (const schedule of schedules as ScheduleEntry[]) {
    if (seen.has(schedule.name)) {
      problems.push(`duplicate schedule name "${schedule.name}"`);
    }
    seen.add(schedule.name);
    if (!DAILY_EXPRESSION.test(schedule.expression)) {
      problems.push(`schedule "${schedule.name}" must be daily, cron(<minute> <hour> * * ? *)`);
    }
    if (schedule.target?.type !== 'sqs' || schedule.target.queue !== QUEUE_NAMES.notification) {
      problems.push(`schedule "${schedule.name}" must target the ${QUEUE_NAMES.notification} queue`);
    }
  }
  if (problems.length > 0) {
    throw new SharedFileError(file, problems);
  }
  return schedules as ScheduleEntry[];
}

/** Checks `tables.json`'s content: unique names, a partition key, on-demand billing (D33). */
export function parseTables(content: unknown, file = TABLES_FILE): TableEntry[] {
  const tables = (content as { tables?: unknown }).tables;
  if (!Array.isArray(tables)) {
    throw new SharedFileError(file, ['"tables" must be an array']);
  }
  const problems: string[] = [];
  const seen = new Set<string>();
  for (const table of tables as TableEntry[]) {
    if (seen.has(table.TableName)) {
      problems.push(`duplicate table "${table.TableName}"`);
    }
    seen.add(table.TableName);
    if (!table.KeySchema?.some((k) => k.KeyType === 'HASH')) {
      problems.push(`table "${table.TableName}" has no partition key`);
    }
    if (table.BillingMode !== 'PAY_PER_REQUEST') {
      problems.push(`table "${table.TableName}" must be PAY_PER_REQUEST`);
    }
  }
  if (problems.length > 0) {
    throw new SharedFileError(file, problems);
  }
  return tables as TableEntry[];
}

/** The rules of `contracts/events/routing.json`. */
export function readRouting(file = ROUTING_FILE): RoutingRule[] {
  return parseRouting(readJson(file), file);
}

/** The entries of `contracts/events/schedules.json`. */
export function readSchedules(file = SCHEDULES_FILE): ScheduleEntry[] {
  return parseSchedules(readJson(file), file);
}

/** The entries of `infra/local/dynamodb/tables.json`. */
export function readTables(file = TABLES_FILE): TableEntry[] {
  return parseTables(readJson(file), file);
}

function readJson(file: string): unknown {
  try {
    return JSON.parse(readFileSync(file, 'utf8')) as unknown;
  } catch (error) {
    throw new SharedFileError(file, [error instanceof Error ? error.message : String(error)]);
  }
}

function deadLetterQueue(name: string): QueueSettings {
  return { name, visibilityTimeoutSeconds: 30, receiveWaitSeconds: 0, retentionDays: 14 };
}
