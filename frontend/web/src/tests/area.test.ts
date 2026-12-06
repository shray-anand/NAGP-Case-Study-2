// AsyncArea's transitions (FR-024, data-model.md §2): loading, then ready, empty or unavailable; a
// reload keeps the value; only the latest run counts.
import { describe, expect, it } from 'vitest';
import { Area } from '#lib/core/area.svelte.ts';
import { GENERIC_ERROR, HTTP_STATUS } from '#lib/core/constants.ts';
import { ApiProblem } from '#lib/core/errors.ts';

/** A promise and the functions that settle it. */
function deferred<T>(): { promise: Promise<T>; resolve: (value: T) => void; reject: (error: unknown) => void } {
  let resolve!: (value: T) => void;
  let reject!: (error: unknown) => void;
  const promise = new Promise<T>((res, rej) => {
    resolve = res;
    reject = rej;
  });
  return { promise, resolve, reject };
}

describe('Area', () => {
  it('starts loading with no value and no message', () => {
    const area = new Area<string[]>();
    expect([area.state, area.value, area.message]).toEqual(['loading', null, null]);
  });

  it('becomes ready with the loaded value', async () => {
    const area = new Area<string[]>();
    await area.run(async () => ['a']);
    expect([area.state, area.value, area.message]).toEqual(['ready', ['a'], null]);
  });

  it('becomes empty when isEmpty says so, keeping the value', async () => {
    const area = new Area<string[]>();
    await area.run(
      async () => [],
      (items) => items.length === 0,
    );
    expect([area.state, area.value]).toEqual(['empty', []]);
  });

  it('becomes unavailable with the message of the failure', async () => {
    const area = new Area<string[]>();
    await area.run(async () => {
      throw new ApiProblem(HTTP_STATUS.unavailable, GENERIC_ERROR, {}, 'corr-9');
    });
    expect([area.state, area.message]).toEqual(['unavailable', `${GENERIC_ERROR} (Reference: corr-9)`]);
  });

  it('uses a page-specific description of the failure when given one', async () => {
    const area = new Area<string[]>();
    await area.run(
      async () => {
        throw new ApiProblem(HTTP_STATUS.forbidden, 'Forbidden');
      },
      undefined,
      () => "You can't view this team's analytics.",
    );
    expect(area.message).toBe("You can't view this team's analytics.");
  });

  it('goes back to loading on a reload, keeping the last value until a new one replaces it', async () => {
    const area = new Area<string[]>();
    await area.run(async () => ['old']);
    const next = deferred<string[]>();
    const reload = area.run(() => next.promise);
    expect([area.state, area.value]).toEqual(['loading', ['old']]);
    next.resolve(['new']);
    await reload;
    expect([area.state, area.value]).toEqual(['ready', ['new']]);
  });

  it('clears the message when a retry starts and when it succeeds', async () => {
    const area = new Area<string[]>();
    await area.run(async () => {
      throw new Error('down');
    });
    const retry = deferred<string[]>();
    const running = area.run(() => retry.promise);
    expect([area.state, area.message]).toEqual(['loading', null]);
    retry.resolve(['back']);
    await running;
    expect([area.state, area.message]).toEqual(['ready', null]);
  });

  it('keeps only the latest run when an earlier one settles last', async () => {
    const area = new Area<string>();
    const first = deferred<string>();
    const second = deferred<string>();
    const a = area.run(() => first.promise);
    const b = area.run(() => second.promise);
    second.resolve('second');
    await b;
    first.resolve('first');
    await a;
    expect(area.value).toBe('second');
    const third = deferred<string>();
    const c = area.run(() => third.promise);
    first.reject(new Error('late'));
    third.resolve('third');
    await c;
    expect([area.state, area.value]).toEqual(['ready', 'third']);
  });

  it('replaces the value after an action and re-reads the empty state', async () => {
    const area = new Area<string[]>();
    await area.run(
      async () => ['a'],
      (items) => items.length === 0,
    );
    area.replace([]);
    expect(area.state).toBe('empty');
    area.replace(['b']);
    expect([area.state, area.value]).toEqual(['ready', ['b']]);
  });
});
