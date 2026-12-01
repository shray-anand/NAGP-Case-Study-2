// Trace propagation for consumers (specs/004-event-pipeline-streaks research R11). Lambda code
// depends only on @opentelemetry/api. With no SDK registered (AWS), the API is a no-op: the span
// keeps the incoming span context, so the outgoing traceparent is the incoming one and the trace ID
// still flows (FR-010). The local dispatcher registers an SDK, so spans reach Jaeger.
import {
  SpanKind,
  SpanStatusCode,
  TraceFlags,
  context,
  trace,
  type Attributes,
  type Context,
  type Span,
} from '@opentelemetry/api';

const TRACEPARENT = /^00-([0-9a-f]{32})-([0-9a-f]{16})-([0-9a-f]{2})$/;
const INVALID_TRACE_ID = '0'.repeat(32);
const INVALID_SPAN_ID = '0'.repeat(16);

export interface TraceparentParts {
  traceId: string;
  spanId: string;
  flags: number;
}

/** Parses a W3C `traceparent` (version 00 only). `undefined` when absent or malformed. */
export function parseTraceparent(value: string | undefined): TraceparentParts | undefined {
  if (value === undefined) {
    return undefined;
  }
  const match = TRACEPARENT.exec(value);
  if (!match || match[1] === INVALID_TRACE_ID || match[2] === INVALID_SPAN_ID) {
    return undefined;
  }
  return { traceId: match[1] as string, spanId: match[2] as string, flags: Number.parseInt(match[3] as string, 16) };
}

/** Formats a span context as a W3C `traceparent`. */
export function formatTraceparent(traceId: string, spanId: string, flags: number): string {
  return `00-${traceId}-${spanId}-${(flags & 0xff).toString(16).padStart(2, '0')}`;
}

/** The context to start a span in: the incoming traceparent as a remote parent, when there is one. */
export function contextFromTraceparent(traceparent: string | undefined, base: Context = context.active()): Context {
  const parent = parseTraceparent(traceparent);
  if (!parent) {
    return base;
  }
  return trace.setSpanContext(base, {
    traceId: parent.traceId,
    spanId: parent.spanId,
    traceFlags: parent.flags & TraceFlags.SAMPLED ? TraceFlags.SAMPLED : TraceFlags.NONE,
    isRemote: true,
  });
}

/** A span around one unit of work, with what logs and outgoing envelopes need from it. */
export interface WorkSpan {
  readonly span: Span;
  readonly context: Context;
  /** The trace ID, when known. Every log entry carries it. */
  readonly traceId: string | undefined;
  readonly spanId: string | undefined;
  /** The traceparent for events published from this work. */
  readonly traceparent: string | undefined;
  /** Runs `fn` with this span active. */
  run<T>(fn: () => Promise<T>): Promise<T>;
  /** Ends the span, marking it failed when `error` is given. */
  end(error?: unknown): void;
}

/**
 * Starts a span named `name` whose parent is `traceparent`. With no tracing SDK registered, the
 * span is non-recording and carries the parent's span context, so `traceparent` comes back
 * unchanged.
 */
export function startWorkSpan(
  tracerName: string,
  name: string,
  traceparent: string | undefined,
  attributes: Attributes = {},
  kind: SpanKind = SpanKind.CONSUMER,
): WorkSpan {
  const parentContext = contextFromTraceparent(traceparent);
  const span = trace.getTracer(tracerName).startSpan(name, { kind, attributes }, parentContext);
  const spanContext = span.spanContext();
  const valid = spanContext.traceId !== INVALID_TRACE_ID && spanContext.spanId !== INVALID_SPAN_ID;
  const activeContext = trace.setSpan(parentContext, span);
  return {
    span,
    context: activeContext,
    traceId: valid ? spanContext.traceId : undefined,
    spanId: valid ? spanContext.spanId : undefined,
    traceparent: valid ? formatTraceparent(spanContext.traceId, spanContext.spanId, spanContext.traceFlags) : traceparent,
    run: (fn) => context.with(activeContext, fn),
    end(error) {
      if (error !== undefined) {
        span.setStatus({ code: SpanStatusCode.ERROR, message: error instanceof Error ? error.name : 'Error' });
      }
      span.end();
    },
  };
}
