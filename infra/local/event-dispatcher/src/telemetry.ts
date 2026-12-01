// Telemetry for the dispatcher and the functions it hosts (specs/004-event-pipeline-streaks
// research R11). Locally the Lambda code runs in this process, so the dispatcher registers the
// OpenTelemetry SDK for it: spans go to Jaeger and log entries to Loki through the collector,
// like the services' do. Each hosted function gets its own service.name, chosen by tracer name
// (the consumer module names its tracer after the function) and by the log entry's `service`.
// In AWS none of this runs: the Lambda code only uses @opentelemetry/api, which is then a no-op.
import {
  ROOT_CONTEXT,
  SeverityNumber,
  TraceFlags,
  context,
  logs,
  trace,
  type Attributes,
  type AttributeValue,
  type Logger as OtelLogger,
  type Tracer,
  type TracerProvider as ApiTracerProvider,
} from '@opentelemetry/api';
import { AsyncLocalStorageContextManager } from '@opentelemetry/context-async-hooks';
import { OTLPLogExporter } from '@opentelemetry/exporter-logs-otlp-http';
import { OTLPTraceExporter } from '@opentelemetry/exporter-trace-otlp-http';
import { resourceFromAttributes } from '@opentelemetry/resources';
import {
  BatchLogRecordProcessor,
  LoggerProvider,
  SimpleLogRecordProcessor,
  type LogRecordExporter,
} from '@opentelemetry/sdk-logs';
import { BatchSpanProcessor, SimpleSpanProcessor, TracerProvider, type SpanExporter } from '@opentelemetry/sdk-trace';
import { ATTR_SERVICE_NAME } from '@opentelemetry/semantic-conventions';
import { setLogSink as setFunctionLogSink, type LogEntry } from '@teampulse/lambda-shared';
import { setLogSink as setDispatcherLogSink } from './log.ts';

export const DISPATCHER_SERVICE = 'event-dispatcher';

export interface TelemetryOptions {
  /** OTLP/HTTP endpoint, for example http://otel-collector:4318. */
  endpoint?: string;
  /** Exporters to use instead of OTLP (tests). Exported synchronously. */
  spanExporter?: SpanExporter;
  logExporter?: LogRecordExporter;
}

export interface Telemetry {
  /** Flushes and stops every provider. */
  shutdown(): Promise<void>;
}

const NOOP: Telemetry = { shutdown: async () => {} };

const SEVERITY: Record<string, SeverityNumber> = {
  Trace: SeverityNumber.TRACE,
  Debug: SeverityNumber.DEBUG,
  Information: SeverityNumber.INFO,
  Warning: SeverityNumber.WARN,
  Error: SeverityNumber.ERROR,
  Critical: SeverityNumber.FATAL,
};

function attributeValue(value: unknown): AttributeValue | undefined {
  if (typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean') {
    return value;
  }
  if (Array.isArray(value) && value.every((v) => typeof v === 'string')) {
    return value as string[];
  }
  return value === undefined || value === null ? undefined : JSON.stringify(value);
}

/** Emits one JSON log entry as an OpenTelemetry log record, linked to its span when it has one. */
function emit(logger: OtelLogger, entry: Record<string, unknown>): void {
  const attributes: Attributes = {};
  for (const [key, value] of Object.entries(entry)) {
    if (key === 'timestamp' || key === 'level' || key === 'message') {
      continue;
    }
    const converted = attributeValue(value);
    if (converted !== undefined) {
      attributes[key] = converted;
    }
  }
  const traceId = typeof entry.traceId === 'string' ? entry.traceId : undefined;
  const spanId = typeof entry.spanId === 'string' ? entry.spanId : undefined;
  const logContext =
    traceId && spanId
      ? trace.setSpanContext(ROOT_CONTEXT, { traceId, spanId, traceFlags: TraceFlags.SAMPLED, isRemote: true })
      : undefined;
  const level = typeof entry.level === 'string' ? entry.level : 'Information';
  logger.emit({
    severityNumber: SEVERITY[level] ?? SeverityNumber.INFO,
    severityText: level,
    body: typeof entry.message === 'string' ? entry.message : '',
    attributes,
    timestamp: typeof entry.timestamp === 'string' ? new Date(entry.timestamp) : new Date(),
    ...(logContext ? { context: logContext } : {}),
  });
}

/** A tracer provider that gives each service its own resource, chosen by tracer name. */
class ServiceTracerProvider implements ApiTracerProvider {
  readonly #providers = new Map<string, TracerProvider>();
  readonly #processor: () => SimpleSpanProcessor | BatchSpanProcessor;

  constructor(processor: () => SimpleSpanProcessor | BatchSpanProcessor) {
    this.#processor = processor;
  }

  #provider(service: string): TracerProvider {
    let provider = this.#providers.get(service);
    if (!provider) {
      provider = new TracerProvider({
        resource: resourceFromAttributes({ [ATTR_SERVICE_NAME]: service }),
        spanProcessors: [this.#processor()],
      });
      this.#providers.set(service, provider);
    }
    return provider;
  }

  getTracer(name: string, version?: string): Tracer {
    return this.#provider(name).getTracer(name, version);
  }

  async shutdown(): Promise<void> {
    await Promise.allSettled([...this.#providers.values()].map((p) => p.shutdown()));
  }
}

/**
 * Registers the tracer provider and the log sinks. Without an endpoint or exporters, nothing is
 * registered and logs go to stdout only.
 */
export function initTelemetry(options: TelemetryOptions): Telemetry {
  if (!options.endpoint && !options.spanExporter && !options.logExporter) {
    return NOOP;
  }
  const endpoint = options.endpoint?.replace(/\/+$/, '');
  const spanProcessor = (): SimpleSpanProcessor | BatchSpanProcessor =>
    options.spanExporter
      ? new SimpleSpanProcessor({ exporter: options.spanExporter })
      : new BatchSpanProcessor({
          exporter: new OTLPTraceExporter({ url: `${endpoint}/v1/traces` }),
          scheduledDelayMillis: 1000,
        });
  const logProcessor = () =>
    options.logExporter
      ? new SimpleLogRecordProcessor({ exporter: options.logExporter })
      : new BatchLogRecordProcessor({ exporter: new OTLPLogExporter({ url: `${endpoint}/v1/logs` }) });

  context.setGlobalContextManager(new AsyncLocalStorageContextManager().enable());
  const tracerProvider = new ServiceTracerProvider(spanProcessor);
  trace.setGlobalTracerProvider(tracerProvider);

  const loggerProviders = new Map<string, LoggerProvider>();
  const loggerFor = (service: string): OtelLogger => {
    let provider = loggerProviders.get(service);
    if (!provider) {
      provider = new LoggerProvider({
        resource: resourceFromAttributes({ [ATTR_SERVICE_NAME]: service }),
        processors: [logProcessor()],
      });
      loggerProviders.set(service, provider);
    }
    return provider.getLogger(service);
  };

  setDispatcherLogSink((line) => {
    process.stdout.write(line + '\n');
    try {
      emit(loggerFor(DISPATCHER_SERVICE), JSON.parse(line) as Record<string, unknown>);
    } catch {
      // A log line that can't be exported is still on stdout.
    }
  });
  setFunctionLogSink((entry: LogEntry) => {
    // Logging must never fail the function's work: the entry was logged after its state was written.
    try {
      process.stdout.write(JSON.stringify(entry) + '\n');
      emit(loggerFor(entry.service), entry);
    } catch {
      // An entry that can't be serialized or exported is dropped.
    }
  });

  return {
    async shutdown() {
      await tracerProvider.shutdown();
      await Promise.allSettled([...loggerProviders.values()].map((p) => p.shutdown()));
      trace.disable();
      logs.disable();
      context.disable();
    },
  };
}
