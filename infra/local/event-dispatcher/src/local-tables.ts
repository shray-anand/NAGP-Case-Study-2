// Creates the DynamoDB tables the hosted functions need, standing in for the CDK
// (specs/004-event-pipeline-streaks research R10). Runs before the dispatcher reports healthy.
import { readFileSync } from 'node:fs';
import {
  CreateTableCommand,
  DescribeTableCommand,
  DescribeTimeToLiveCommand,
  UpdateTimeToLiveCommand,
  type CreateTableCommandInput,
} from '@aws-sdk/client-dynamodb';
import { log } from './log.ts';

/** One CreateTable input, plus the attribute to turn TTL on for. */
export type TableDefinition = CreateTableCommandInput & { timeToLiveAttribute?: string };

/** The parts of a DynamoDB client used here. */
export interface TableClient {
  send(command: object): Promise<unknown>;
}

/** Reads `tables` from the definitions file (infra/local/dynamodb/tables.json). */
export function readTablesFile(file: string): TableDefinition[] {
  const content = JSON.parse(readFileSync(file, 'utf8')) as { tables?: TableDefinition[] };
  if (!Array.isArray(content.tables)) {
    throw new Error(`${file} has no "tables" array`);
  }
  return content.tables;
}

const named = (error: unknown, name: string): boolean => error instanceof Error && error.name === name;

async function exists(client: TableClient, tableName: string): Promise<boolean> {
  try {
    await client.send(new DescribeTableCommand({ TableName: tableName }));
    return true;
  } catch (error) {
    if (named(error, 'ResourceNotFoundException')) {
      return false;
    }
    throw error;
  }
}

async function ensureTable(client: TableClient, table: TableDefinition): Promise<'created' | 'exists'> {
  const { timeToLiveAttribute, ...input } = table;
  const tableName = input.TableName as string;
  let result: 'created' | 'exists' = 'exists';
  if (!(await exists(client, tableName))) {
    try {
      await client.send(new CreateTableCommand(input));
      result = 'created';
    } catch (error) {
      if (!named(error, 'ResourceInUseException')) {
        throw error;
      }
    }
  }
  // Checked on an existing table too: a TTL step that failed after CreateTable is retried here.
  if (timeToLiveAttribute) {
    await ensureTimeToLive(client, tableName, timeToLiveAttribute);
  }
  return result;
}

async function ensureTimeToLive(client: TableClient, tableName: string, attribute: string): Promise<void> {
  const described = (await client.send(new DescribeTimeToLiveCommand({ TableName: tableName }))) as {
    TimeToLiveDescription?: { TimeToLiveStatus?: string };
  };
  const status = described.TimeToLiveDescription?.TimeToLiveStatus;
  if (status === 'ENABLED' || status === 'ENABLING') {
    return;
  }
  await client.send(
    new UpdateTimeToLiveCommand({
      TableName: tableName,
      TimeToLiveSpecification: { AttributeName: attribute, Enabled: true },
    }),
  );
}

export interface EnsureOptions {
  /** Give up after this long. Default 60 s. */
  deadlineMs?: number;
  /** Wait between attempts while DynamoDB is unreachable. Default 1 s. */
  retryDelayMs?: number;
  sleep?: (ms: number) => Promise<void>;
  now?: () => number;
}

/**
 * Creates every table in `tables` that doesn't exist yet and turns on its TTL. Retries while
 * DynamoDB can't be reached, until the deadline. Returns the names of the tables it created.
 */
export async function ensureTables(client: TableClient, tables: readonly TableDefinition[], options: EnsureOptions = {}): Promise<string[]> {
  const deadlineMs = options.deadlineMs ?? 60_000;
  const retryDelayMs = options.retryDelayMs ?? 1000;
  const sleep = options.sleep ?? ((ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms)));
  const now = options.now ?? Date.now;
  const deadline = now() + deadlineMs;

  const created: string[] = [];
  for (const table of tables) {
    for (;;) {
      try {
        const outcome = await ensureTable(client, table);
        if (outcome === 'created') {
          created.push(table.TableName as string);
          log('Information', 'local-tables', `Created table ${table.TableName}`, { eventName: 'local_table_created' });
        } else {
          log('Information', 'local-tables', `Table ${table.TableName} already exists`);
        }
        break;
      } catch (error) {
        if (now() >= deadline) {
          throw error;
        }
        log('Warning', 'local-tables', `DynamoDB isn't reachable yet; retrying table ${table.TableName}`, {
          errorCode: error instanceof Error ? error.name : 'Error',
        });
        await sleep(retryDelayMs);
      }
    }
  }
  return created;
}
