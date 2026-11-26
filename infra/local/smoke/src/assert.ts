// Small assertion and HTTP helpers shared by the checks.

export class CheckError extends Error {}

export function expect(condition: unknown, message: string): asserts condition {
  if (!condition) {
    throw new CheckError(message);
  }
}

export function expectEqual<T>(actual: T, expected: T, what: string): void {
  if (actual !== expected) {
    throw new CheckError(`${what}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`);
  }
}

export const GATEWAY_URL = process.env.GATEWAY_URL ?? 'http://gateway';

export const CORRELATION_ID_PATTERN = /^[A-Za-z0-9._-]{1,64}$/;

/** fetch with a timeout, so an unreachable host fails fast instead of hanging. */
export async function get(url: string, headers: Record<string, string> = {}, timeoutMs = 5000): Promise<Response> {
  return fetch(url, { headers, signal: AbortSignal.timeout(timeoutMs), redirect: 'manual' });
}

/**
 * Expects an RFC 9457 problem response (data-model.md section 3) whose correlationId matches the
 * single X-Correlation-ID header.
 */
export async function expectProblem(response: Response, status: number): Promise<Record<string, unknown>> {
  expectEqual(response.status, status, 'status');
  const contentType = response.headers.get('content-type') ?? '';
  expect(
    contentType.startsWith('application/problem+json'),
    `content-type: expected application/problem+json, got ${contentType}`,
  );
  const body = (await response.json()) as Record<string, unknown>;
  for (const field of ['type', 'title', 'status', 'correlationId']) {
    expect(field in body, `problem body has no "${field}"`);
  }
  expectEqual(body.status, status, 'problem status');
  expectEqual(body.correlationId, response.headers.get('x-correlation-id'), 'problem correlationId vs X-Correlation-ID');
  return body;
}

export const sleep = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms));
