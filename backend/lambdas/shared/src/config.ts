// Settings for a consumer (specs/004-event-pipeline-streaks data-model.md section 10).
// Every per-function setting is prefixed with the function's name in upper snake case
// (STREAK_PROCESSOR_TABLE_NAME), because locally all functions share the dispatcher's environment
// (research R4). AWS endpoints are not read here: the SDK reads AWS_ENDPOINT_URL_<SERVICE> itself
// (research R9).

/** A required setting is missing or empty. The message names the setting, never a value. */
export class MissingSettingError extends Error {
  readonly setting: string;

  constructor(setting: string) {
    super(`Setting ${setting} is required.`);
    this.name = 'MissingSettingError';
    this.setting = setting;
  }
}

/** `streak-processor` → `STREAK_PROCESSOR`. */
export function settingPrefix(functionName: string): string {
  return functionName.replace(/[^A-Za-z0-9]+/g, '_').toUpperCase();
}

/** The full name of a per-function setting, for example `STREAK_PROCESSOR_TABLE_NAME`. */
export function functionSettingName(functionName: string, key: string): string {
  return `${settingPrefix(functionName)}_${key}`;
}

/** Reads a required setting. Throws MissingSettingError when it is missing or blank. */
export function requireSetting(env: NodeJS.ProcessEnv, name: string): string {
  const value = env[name];
  if (value === undefined || value.trim() === '') {
    throw new MissingSettingError(name);
  }
  return value.trim();
}

/** The settings every consumer needs. */
export interface ConsumerSettings {
  /** The consumer's own DynamoDB table. */
  tableName: string;
  /** The consumer's own dead-letter queue (system design D22). */
  deadLetterQueueUrl: string;
  /** The bus outgoing events are published to. */
  eventBusName: string;
}

/** Reads the consumer's settings from `env`. Throws MissingSettingError for the first missing one. */
export function readConsumerSettings(functionName: string, env: NodeJS.ProcessEnv = process.env): ConsumerSettings {
  return {
    tableName: requireSetting(env, functionSettingName(functionName, 'TABLE_NAME')),
    deadLetterQueueUrl: requireSetting(env, functionSettingName(functionName, 'DEAD_LETTER_QUEUE_URL')),
    eventBusName: requireSetting(env, 'EVENT_BUS_NAME'),
  };
}
