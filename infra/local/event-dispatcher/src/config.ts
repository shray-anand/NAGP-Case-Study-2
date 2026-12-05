// The dispatcher's settings (specs/004-event-pipeline-streaks data-model.md section 10). Invalid
// settings stop startup with exit code 1; messages name the setting, never its value.
import { functionSettingName } from '@teampulse/lambda-shared';
import { DEFAULT_ROUTING_FILE } from './routing.ts';
import { DEFAULT_SCHEDULES_FILE } from './schedules.ts';

export const DEFAULT_TABLES_FILE = '/app/infra/local/dynamodb/tables.json';

export interface DispatcherConfig {
  port: number;
  routingFile: string;
  tablesFile: string;
  /** Retries after a failed invocation (Lambda's async invoke uses 2). */
  retryAttempts: number;
  /** The first retry's delay; each later one doubles it. */
  retryBaseDelayMs: number;
  /** How long a hosted function may run before the attempt fails. */
  invokeTimeoutMs: number;
  /** How many invocations may run at once (Lambda's reserved concurrency). */
  maxConcurrentInvocations: number;
  region: string;
  /** OTLP/HTTP endpoint of the collector. Unset → no export. */
  otlpEndpoint: string | undefined;
  /** The scheduled messages (specs/007-notifications-reminders research R10). */
  schedulesFile: string;
  /** False arms no schedule timer; the local run route still works. */
  schedulesEnabled: boolean;
}

/** One or more settings are invalid. */
export class ConfigError extends Error {
  readonly problems: readonly string[];

  constructor(problems: readonly string[]) {
    super(`Invalid settings: ${problems.join('; ')}`);
    this.name = 'ConfigError';
    this.problems = problems;
  }
}

function integer(env: NodeJS.ProcessEnv, name: string, fallback: number, min: number, max: number, problems: string[]): number {
  const raw = env[name];
  if (raw === undefined || raw.trim() === '') {
    return fallback;
  }
  if (!/^\d+$/.test(raw.trim()) || Number(raw) < min || Number(raw) > max) {
    problems.push(`${name} must be an integer from ${min} to ${max}`);
    return fallback;
  }
  return Number(raw);
}

function flag(env: NodeJS.ProcessEnv, name: string, fallback: boolean, problems: string[]): boolean {
  const raw = env[name]?.trim().toLowerCase();
  if (raw === undefined || raw === '') {
    return fallback;
  }
  if (raw !== 'true' && raw !== 'false') {
    problems.push(`${name} must be true or false`);
    return fallback;
  }
  return raw === 'true';
}

/** Reads and validates the settings. Throws ConfigError listing every problem. */
export function loadConfig(env: NodeJS.ProcessEnv = process.env): DispatcherConfig {
  const problems: string[] = [];
  const config: DispatcherConfig = {
    port: integer(env, 'PORT', 8080, 1, 65535, problems),
    routingFile: env.ROUTING_FILE?.trim() || DEFAULT_ROUTING_FILE,
    tablesFile: env.LOCAL_TABLES_FILE?.trim() || DEFAULT_TABLES_FILE,
    retryAttempts: integer(env, 'DELIVERY_RETRY_ATTEMPTS', 2, 0, 5, problems),
    retryBaseDelayMs: integer(env, 'DELIVERY_RETRY_BASE_DELAY_MS', 2000, 100, 60000, problems),
    invokeTimeoutMs: integer(env, 'INVOKE_TIMEOUT_MS', 10000, 1000, 60000, problems),
    maxConcurrentInvocations: integer(env, 'MAX_CONCURRENT_INVOCATIONS', 10, 1, 100, problems),
    region: env.AWS_REGION?.trim() ?? '',
    otlpEndpoint: env.OTEL_EXPORTER_OTLP_ENDPOINT?.trim() || undefined,
    schedulesFile: env.SCHEDULES_FILE?.trim() || DEFAULT_SCHEDULES_FILE,
    schedulesEnabled: flag(env, 'SCHEDULES_ENABLED', true, problems),
  };
  if (config.region === '') {
    problems.push('AWS_REGION is required');
  }
  if (problems.length > 0) {
    throw new ConfigError(problems);
  }
  return config;
}

/** The dead-letter queue URL of `functionName` (`<FUNCTION>_DEAD_LETTER_QUEUE_URL`), if set. */
export function deadLetterQueueUrl(functionName: string, env: NodeJS.ProcessEnv = process.env): string | undefined {
  const value = env[functionSettingName(functionName, 'DEAD_LETTER_QUEUE_URL')]?.trim();
  return value === undefined || value === '' ? undefined : value;
}
