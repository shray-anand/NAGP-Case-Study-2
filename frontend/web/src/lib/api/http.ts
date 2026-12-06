// The API client's one request path (research R12): a bearer header from the session, the 401 rule
// from contracts/web-routes.md, and problem details parsed into ApiProblem.
import { goto } from '$app/navigation';
import { GENERIC_ERROR, HTTP_STATUS } from '#lib/core/constants.ts';
import { ApiProblem } from '#lib/core/errors.ts';
import { signInUrl } from '#lib/core/return-to.ts';
import { session } from '#lib/session/session.svelte.ts';
import { CORRELATION_HEADER } from './constants.ts';
import type { Exchange, RequestOptions } from './types.ts';

/** Calls the API and returns the parsed JSON body (undefined for 204), or throws ApiProblem. */
export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  return (await exchange<T>(path, options)).body;
}

/**
 * Calls the API and returns the status with the parsed JSON body, or throws ApiProblem. For
 * operations whose success codes differ in meaning, such as a join's 201 and 200.
 */
export async function exchange<T>(path: string, options: RequestOptions = {}): Promise<Exchange<T>> {
  const { method = 'GET', body, auth = true, query } = options;
  const headers: Record<string, string> = { Accept: 'application/json' };
  const token = auth ? session.accessToken : null;
  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  let response: Response;
  try {
    response = await fetch(withQuery(path, query), {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiProblem(0, GENERIC_ERROR);
  }

  if (response.ok) {
    const parsed = response.status === HTTP_STATUS.noContent ? undefined : ((await response.json()) as T);
    return { status: response.status, body: parsed as T };
  }

  // FR-035: a request that carried the session and got 401 means the session has ended.
  if (response.status === HTTP_STATUS.unauthorized && token) {
    session.signOut();
    await goto(signInUrl(new URL(window.location.href)), { replace: true });
  }

  throw await toProblem(response);
}

/** `path` with the non-empty query parameters appended. */
function withQuery(path: string, query: RequestOptions['query']): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (Array.isArray(value)) {
      for (const item of value) {
        params.append(key, item);
      }
    } else if (value !== null && value !== undefined && value !== '') {
      params.set(key, String(value));
    }
  }
  const search = params.toString();
  return search ? `${path}?${search}` : path;
}

/** The ApiProblem for a failed response. Server errors never show their body. */
async function toProblem(response: Response): Promise<ApiProblem> {
  const headerId = response.headers.get(CORRELATION_HEADER);
  if (response.status >= HTTP_STATUS.serverError) {
    return new ApiProblem(response.status, GENERIC_ERROR, {}, headerId);
  }
  let problem: Record<string, unknown> = {};
  try {
    problem = (await response.json()) as Record<string, unknown>;
  } catch {
    // Not JSON: fall back to the generic message below.
  }
  const detail = typeof problem.detail === 'string' && problem.detail ? problem.detail : GENERIC_ERROR;
  const correlationId = typeof problem.correlationId === 'string' ? problem.correlationId : headerId;
  return new ApiProblem(response.status, detail, fieldErrors(problem.errors), correlationId);
}

/** A ValidationProblem's field errors, keeping only string messages. */
function fieldErrors(errors: unknown): Record<string, string[]> {
  if (typeof errors !== 'object' || errors === null) {
    return {};
  }
  const result: Record<string, string[]> = {};
  for (const [field, messages] of Object.entries(errors)) {
    if (Array.isArray(messages)) {
      result[field] = messages.filter((m): m is string => typeof m === 'string');
    }
  }
  return result;
}
