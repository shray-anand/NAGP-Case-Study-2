// @teampulse/lambda-shared: the shared consumer module (specs/004-event-pipeline-streaks
// contracts/consumer-module.md). Every event consumer imports it by package name.
export {
  MAX_PROCESS_ATTEMPTS,
  createConsumer,
  type ConsumerDefinition,
  type ConsumerDependencies,
  type ConsumerHandler,
  type InvocationContext,
  type ProcessContext,
  type ProcessResult,
  type TransactWrite,
} from './consumer.ts';
export {
  MissingSettingError,
  functionSettingName,
  readConsumerSettings,
  requireSetting,
  settingPrefix,
  type ConsumerSettings,
} from './config.ts';
export {
  INVALID_EVENT_ERROR_CODE,
  MAX_ERROR_MESSAGE_LENGTH,
  deadLetterAttributes,
  sendToDeadLetterQueue,
  type DeadLetterReason,
} from './dead-letter.ts';
export {
  createEventChecker,
  validateEnvelope,
  validateEvent,
  type CheckResult,
  type Envelope,
  type EventKind,
  type EventSchema,
  type IncomingEvent,
} from './envelope.ts';
export { createLogger, setLogSink, type Level, type LogEntry, type LogFields, type LogSink, type Logger } from './logger.ts';
export {
  PROCESSED_EVENT_SORT_KEY,
  PROCESSED_EVENT_TTL_DAYS,
  getProcessedEvent,
  markSent,
  processedEventItem,
  processedEventKey,
  type ProcessedEventRecord,
  type ProcessingOutcome,
  type StoredOutgoingEvent,
} from './processed-events.ts';
export {
  InvalidOutgoingEventError,
  PublishFailedError,
  buildOutgoing,
  outgoingEventId,
  publishEvents,
  type OutgoingEvent,
} from './publisher.ts';
export {
  contextFromTraceparent,
  formatTraceparent,
  parseTraceparent,
  startWorkSpan,
  type TraceparentParts,
  type WorkSpan,
} from './tracing.ts';
