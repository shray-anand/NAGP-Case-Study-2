// Local stand-in for the teampulse EventBridge bus and the Lambda platform
// (contracts/event-dispatcher-putevents.md; specs/004-event-pipeline-streaks
// contracts/dispatcher-delivery.md). Startup runs in order, and /health is served only after it:
//   1. settings, the routing file, and a handler and dead-letter queue for every Lambda target
//      (then the queue targets' URLs and the schedules file, specs/007-notifications-reminders)
//   2. telemetry
//   3. the local DynamoDB tables
//   4. listen
//      (after arming the schedule timers, specs/007-notifications-reminders)
import { createServer, type IncomingMessage, type ServerResponse } from 'node:http';
import { DynamoDBClient } from '@aws-sdk/client-dynamodb';
import { SQSClient } from '@aws-sdk/client-sqs';
import { sendToDeadLetterQueue } from '@teampulse/lambda-shared';
import { ConfigError, deadLetterQueueUrl, loadConfig, type DispatcherConfig } from './config.ts';
import { handleDeadLetters } from './dead-letters.ts';
import { Deliverer } from './delivery.ts';
import { FUNCTIONS, checkTargets, lambdaTargets, loadHandlers } from './functions.ts';
import { ensureTables, readTablesFile } from './local-tables.ts';
import { log } from './log.ts';
import { handlePutEvents } from './put-events.ts';
import { QueueForwarder, checkQueueTargets, queueTargets, queueUrl } from './queues.ts';
import { RecentEvents, handleRecentEvents } from './recent-events.ts';
import { RoutingFileError, loadRouting, type Router } from './routing.ts';
import { Scheduler, SchedulesFileError, checkScheduleTargets, handleScheduleRun, loadSchedules, runPathName, scheduleQueues, type Schedule } from './schedules.ts';
import { initTelemetry, type Telemetry } from './telemetry.ts';

// 10 entries of up to 256 KB each, plus JSON overhead.
const MAX_BODY_BYTES = 3 * 1024 * 1024;

function fail(category: string, message: string, problems: readonly string[]): never {
  log('Critical', category, `${message}: ${problems.join('; ')}`, { problems });
  process.exit(1);
}

function send(res: ServerResponse, status: number, body: unknown, contentType = 'application/json'): void {
  const payload = JSON.stringify(body);
  res.writeHead(status, { 'Content-Type': contentType, 'Content-Length': Buffer.byteLength(payload) });
  res.end(payload);
}

function readBody(req: IncomingMessage): Promise<string | undefined> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    let size = 0;
    req.on('data', (chunk: Buffer) => {
      size += chunk.length;
      if (size > MAX_BODY_BYTES) {
        resolve(undefined);
        req.destroy();
        return;
      }
      chunks.push(chunk);
    });
    req.on('end', () => resolve(Buffer.concat(chunks).toString('utf8')));
    req.on('error', reject);
  });
}

async function start(): Promise<void> {
  // 1. Settings, routing and targets.
  let config: DispatcherConfig;
  try {
    config = loadConfig();
  } catch (error) {
    fail('config', 'Invalid settings', error instanceof ConfigError ? error.problems : [String(error)]);
  }
  let router: Router;
  try {
    router = loadRouting(config.routingFile);
    log('Information', 'routing', `Loaded ${router.rules.length} routing rule(s) from ${config.routingFile}`);
  } catch (error) {
    fail('routing', `Invalid routing file ${config.routingFile}`, error instanceof RoutingFileError ? error.problems : [String(error)]);
  }
  const targetProblems = checkTargets(router, FUNCTIONS);
  if (targetProblems.length > 0) {
    fail('routing', 'Routing targets that cannot be delivered to', targetProblems);
  }
  // Queue targets need their URL (specs/007-notifications-reminders research R12).
  const queueProblems = checkQueueTargets(router);
  if (queueProblems.length > 0) {
    fail('routing', 'Routing targets that cannot be forwarded to', queueProblems);
  }
  // Scheduled messages (specs/007-notifications-reminders research R10, R12).
  let schedules: Schedule[];
  try {
    schedules = loadSchedules(config.schedulesFile);
    log('Information', 'schedules', `Loaded ${schedules.length} schedule(s) from ${config.schedulesFile}`);
  } catch (error) {
    fail('schedules', `Invalid schedules file ${config.schedulesFile}`, error instanceof SchedulesFileError ? error.problems : [String(error)]);
  }
  const scheduleProblems = checkScheduleTargets(schedules);
  if (scheduleProblems.length > 0) {
    fail('schedules', 'Schedule targets that cannot be sent to', scheduleProblems);
  }

  // 2. Telemetry, before any hosted function is loaded or invoked.
  const telemetry: Telemetry = initTelemetry({ endpoint: config.otlpEndpoint });

  // 3. Local tables. The endpoint comes from AWS_ENDPOINT_URL_DYNAMODB.
  try {
    await ensureTables(new DynamoDBClient({ region: config.region }), readTablesFile(config.tablesFile));
  } catch (error) {
    fail('local-tables', 'Could not create the local tables', [error instanceof Error ? `${error.name}: ${error.message}` : String(error)]);
  }

  const handlers = await loadHandlers(router, FUNCTIONS);
  const queues = new Map<string, string>(
    lambdaTargets(router).map((name) => [name, deadLetterQueueUrl(name) as string]),
  );
  // The endpoint comes from AWS_ENDPOINT_URL_SQS.
  const sqs = new SQSClient({ region: config.region });
  const deliverer = new Deliverer({
    handlers,
    retryAttempts: config.retryAttempts,
    retryBaseDelayMs: config.retryBaseDelayMs,
    invokeTimeoutMs: config.invokeTimeoutMs,
    maxConcurrency: config.maxConcurrentInvocations,
    region: config.region,
    deadLetter: (functionName, event, reason) =>
      sendToDeadLetterQueue(sqs, queues.get(functionName) as string, event, reason),
  });

  // Queue targets: forwarded after answering, independently of Lambda delivery (research R12 of slice 8).
  const forwarder = new QueueForwarder({
    sender: sqs,
    queueUrls: new Map([...queueTargets(router), ...scheduleQueues(schedules)].map((queue) => [queue, queueUrl(queue) as string])),
    retryAttempts: config.retryAttempts,
    retryBaseDelayMs: config.retryBaseDelayMs,
    region: config.region,
  });
  const queueDeadLetters = new Map(
    queueTargets(router).flatMap((queue) => {
      const url = deadLetterQueueUrl(queue);
      return url === undefined ? [] : [[queue, url] as const];
    }),
  );

  const scheduler = new Scheduler({ schedules, sender: forwarder, region: config.region, enabled: config.schedulesEnabled });

  // The newest accepted entries, for GET /_local/events (local only, research R17 of slice 4).
  const recent = new RecentEvents();

  const server = createServer(async (req, res) => {
    try {
      if (req.method === 'GET' && req.url === '/health') {
        send(res, 200, { status: 'ok' });
        return;
      }

      const url = new URL(req.url ?? '/', 'http://localhost');
      if (req.method === 'GET' && url.pathname === '/_local/events') {
        const result = handleRecentEvents(url.searchParams, recent);
        send(res, result.status, result.body);
        return;
      }
      if (req.method === 'GET' && url.pathname === '/_local/dead-letters') {
        const result = await handleDeadLetters(url.searchParams, queues, sqs, queueDeadLetters);
        send(res, result.status, result.body);
        return;
      }

      const scheduleName = req.method === 'POST' ? runPathName(url.pathname) : undefined;
      if (scheduleName !== undefined) {
        const result = await handleScheduleRun(scheduleName, url.searchParams, scheduler);
        send(res, result.status, result.body);
        return;
      }

      if (req.method === 'POST' && req.url === '/') {
        const body = await readBody(req);
        if (body === undefined) {
          send(res, 413, { __type: 'ValidationException', message: 'Request body too large.' }, 'application/x-amz-json-1.1');
          return;
        }
        const target = req.headers['x-amz-target'];
        const result = handlePutEvents(Array.isArray(target) ? target[0] : target, body, router, recent);
        send(res, result.status, result.body, 'application/x-amz-json-1.1');
        // Deliver only after answering, as EventBridge does (research R2).
        for (const entry of result.accepted ?? []) {
          setImmediate(() => deliverer.deliver(entry));
        }
        for (const entry of result.accepted ?? []) {
          setImmediate(() => forwarder.forward(entry));
        }
        return;
      }

      send(res, 404, { message: 'Not found.' });
    } catch (error) {
      log('Error', 'server', 'Unhandled error while processing a request', {
        exception: error instanceof Error ? (error.stack ?? error.message) : String(error),
      });
      if (!res.headersSent) {
        send(res, 500, { __type: 'InternalException', message: 'Internal error.' });
      }
    }
  });

  // Arm the schedule timers (specs/007-notifications-reminders research R12).
  scheduler.start();

  // 4. Listen.
  server.listen(config.port, () => {
    log('Information', 'server', `event-dispatcher listening on port ${config.port}`);
  });

  for (const signal of ['SIGTERM', 'SIGINT'] as const) {
    process.on(signal, () => {
      scheduler.stop();
      server.close(() => {
        void telemetry.shutdown().finally(() => process.exit(0));
      });
    });
  }
}

await start();
