// Local stand-in for the teampulse EventBridge bus (contracts/event-dispatcher-putevents.md).
import { createServer, type IncomingMessage, type ServerResponse } from 'node:http';
import { log } from './log.ts';
import { handlePutEvents } from './put-events.ts';
import { RecentEvents, handleRecentEvents } from './recent-events.ts';
import { DEFAULT_ROUTING_FILE, RoutingFileError, loadRouting, type Router } from './routing.ts';

const port = Number(process.env.PORT ?? 8080);
const routingFile = process.env.ROUTING_FILE ?? DEFAULT_ROUTING_FILE;
// 10 entries of up to 256 KB each, plus JSON overhead.
const MAX_BODY_BYTES = 3 * 1024 * 1024;

// The newest accepted entries, for GET /_local/events (local only, research R17).
const recent = new RecentEvents();

// The routing file is loaded before listening, so /health is only ever healthy once it has loaded.
let router: Router;
try {
  router = loadRouting(routingFile);
  log('Information', 'routing', `Loaded ${router.rules.length} routing rule(s) from ${routingFile}`);
} catch (error) {
  const problems = error instanceof RoutingFileError ? error.problems : [String(error)];
  log('Critical', 'routing', `Invalid routing file ${routingFile}: ${problems.join('; ')}`, { problems });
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

    if (req.method === 'POST' && req.url === '/') {
      const body = await readBody(req);
      if (body === undefined) {
        send(res, 413, { __type: 'ValidationException', message: 'Request body too large.' }, 'application/x-amz-json-1.1');
        return;
      }
      const target = req.headers['x-amz-target'];
      const result = handlePutEvents(Array.isArray(target) ? target[0] : target, body, router, recent);
      send(res, result.status, result.body, 'application/x-amz-json-1.1');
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

server.listen(port, () => {
  log('Information', 'server', `event-dispatcher listening on port ${port}`);
});

for (const signal of ['SIGTERM', 'SIGINT'] as const) {
  process.on(signal, () => server.close(() => process.exit(0)));
}
