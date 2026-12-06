// DayLogger (specs/009-ui-makeover-standards data-model.md section 3, FR-012): the pending day, a
// 2xx calling onLogged once, a 503 offering Retry of the same attempt, a 409 reloading the habit,
// and any other failure through toMessage.
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { ActivityEntry } from '#lib/api/types.ts';
import { GENERIC_ERROR, HTTP_STATUS } from '#lib/core/constants.ts';
import { DayLogger } from '#lib/habits/day-logger.svelte.ts';
import { habitMessages } from '#lib/messages/habits.ts';
import { CONFLICT_DETAIL, RIBBON_TODAY as today } from './constants.ts';
import { deferred, entry, json, problem, stubFetch } from './support.ts';

function logger() {
  const onLogged = vi.fn<(entry: ActivityEntry) => void>();
  const reload = vi.fn<(detail: string) => void>();
  return { logger: new DayLogger({ habitId: 'habit-1', onLogged, reload }), onLogged, reload };
}

describe('DayLogger', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('holds the day pending during the request and ignores a second log meanwhile', async () => {
    const response = deferred<Response>();
    const fetch = stubFetch(() => response.promise as unknown as Response);
    const { logger: day, onLogged } = logger();
    const first = day.log(today, 'done');
    expect(day.pendingDay).toBe(today);
    await day.log(today, 'missed');
    expect(fetch).toHaveBeenCalledTimes(1);
    response.resolve(json(entry({ activityDate: today }), HTTP_STATUS.created));
    await first;
    expect(day.pendingDay).toBeNull();
    expect(onLogged).toHaveBeenCalledTimes(1);
  });

  it('passes the stored entry to onLogged once after a 2xx, with no message', async () => {
    const stored = entry({ activityDate: today, status: 'missed' });
    const fetch = stubFetch(json(stored));
    const { logger: day, onLogged, reload } = logger();
    await day.log(today, 'missed');
    expect(String(fetch.mock.calls[0]![0])).toBe(`/api/tracking/habits/habit-1/entries/${today}`);
    expect(onLogged).toHaveBeenCalledTimes(1);
    expect(onLogged).toHaveBeenCalledWith(stored);
    expect(reload).not.toHaveBeenCalled();
    expect([day.message, day.canRetry]).toEqual([null, false]);
  });

  it('after a 503 keeps the status, says nothing was saved and retries the same attempt', async () => {
    const fetch = stubFetch(problem(HTTP_STATUS.unavailable), json(entry({ activityDate: today })));
    const { logger: day, onLogged } = logger();
    await day.log(today, 'done');
    expect(onLogged).not.toHaveBeenCalled();
    expect([day.message, day.canRetry]).toEqual([habitMessages.notSaved, true]);
    expect(day.lastAttempt).toEqual({ day: today, status: 'done' });
    await day.retry();
    expect(fetch).toHaveBeenCalledTimes(2);
    expect(JSON.parse(String(fetch.mock.calls[1]![1]!.body))).toEqual({ status: 'done' });
    expect(onLogged).toHaveBeenCalledTimes(1);
    expect([day.message, day.canRetry, day.lastAttempt]).toEqual([null, false, null]);
  });

  it('after a 409 shows the reason and asks the page to reload the habit', async () => {
    stubFetch(problem(HTTP_STATUS.conflict, { detail: CONFLICT_DETAIL }));
    const { logger: day, onLogged, reload } = logger();
    await day.log(today, 'done');
    expect(day.message).toBe(CONFLICT_DETAIL);
    expect(day.canRetry).toBe(false);
    expect(reload).toHaveBeenCalledWith(CONFLICT_DETAIL);
    expect(onLogged).not.toHaveBeenCalled();
  });

  it('turns any other failure into text through toMessage, without Retry', async () => {
    stubFetch(() => {
      throw new TypeError('network');
    });
    const { logger: day } = logger();
    await day.log(today, 'done');
    expect(day.message).toBe(GENERIC_ERROR);
    expect(day.canRetry).toBe(false);
  });

  it('does nothing on retry when there is nothing to repeat', async () => {
    const fetch = stubFetch();
    const { logger: day } = logger();
    await day.retry();
    expect(fetch).not.toHaveBeenCalled();
  });
});
