// JSON logger for consumers (specs/004-event-pipeline-streaks data-model.md section 9). One object
// per line on stdout, as Lambda expects. Entries carry opaque identifiers and counts only: never
// event `data` values, streak values, statuses, activity types or names (constitution Principle I).

export type Level = 'Debug' | 'Information' | 'Warning' | 'Error';

export interface LogFields {
  eventName?: string;
  [key: string]: unknown;
}

/** A finished log entry, as written. */
export type LogEntry = Record<string, unknown> & {
  timestamp: string;
  level: Level;
  service: string;
  message: string;
};

/** Receives every entry. The default writes one JSON line to stdout. */
export type LogSink = (entry: LogEntry) => void;

const stdoutSink: LogSink = (entry) => {
  process.stdout.write(JSON.stringify(entry) + '\n');
};

let sink: LogSink = stdoutSink;

/**
 * Replaces the sink for every logger. The dispatcher uses it to also export entries over OTLP, and
 * tests use it to capture them. `undefined` restores stdout.
 */
export function setLogSink(next: LogSink | undefined): void {
  sink = next ?? stdoutSink;
}

export interface Logger {
  log(level: Level, message: string, fields?: LogFields): void;
  /** A logger whose entries also carry `fields`, for example the event being processed. */
  child(fields: LogFields): Logger;
}

function build(service: string, base: LogFields): Logger {
  return {
    log(level, message, fields = {}) {
      const entry: LogEntry = { timestamp: new Date().toISOString(), level, service, message };
      for (const source of [base, fields]) {
        for (const [key, value] of Object.entries(source)) {
          if (value !== undefined && !(key in entry)) {
            entry[key] = value;
          }
        }
      }
      sink(entry);
    },
    child(fields) {
      return build(service, { ...base, ...fields });
    },
  };
}

/** A logger for one consumer. `service` is the function name, which Loki labels by. */
export function createLogger(consumer: string, base: LogFields = {}): Logger {
  return build(consumer, { consumer, ...base });
}
