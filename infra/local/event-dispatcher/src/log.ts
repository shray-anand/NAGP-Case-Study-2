// JSON logger for the event-dispatcher: one object per line on stdout (data-model.md section 4).

export type Level = 'Trace' | 'Debug' | 'Information' | 'Warning' | 'Error' | 'Critical';

export interface LogFields {
  eventName?: string;
  correlationId?: string;
  [key: string]: unknown;
}

export type LogSink = (line: string) => void;

let sink: LogSink = (line) => process.stdout.write(line + '\n');

/** Replaces the output sink. Tests use it to capture entries. */
export function setLogSink(next: LogSink): void {
  sink = next;
}

export function log(level: Level, category: string, message: string, fields: LogFields = {}): void {
  const entry: Record<string, unknown> = {
    timestamp: new Date().toISOString(),
    level,
    service: 'event-dispatcher',
    category,
    message,
  };
  for (const [key, value] of Object.entries(fields)) {
    if (value !== undefined && !(key in entry)) {
      entry[key] = value;
    }
  }
  sink(JSON.stringify(entry));
}
