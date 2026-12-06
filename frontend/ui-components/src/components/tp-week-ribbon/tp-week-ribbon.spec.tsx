// tp-week-ribbon behaviour (FR-009 to FR-012, research R3, contracts/ui-components.md): the days and
// their marks, the band, selection, logging events, pending and messages, read-only, the keyboard
// and reduced motion.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, h, it, render, vi } from '@stencil/vitest';
import { RIBBON_WEEK, SAMPLE_TEXT as T } from '../../tests/constants';
import { formatDayAndMonth, formatWeekday } from '../../utils/dates';
import type { RibbonDay } from './types';

/** This spec's folder, for reading the stylesheets (jsdom's URL isn't Node's). */
const here = dirname(fileURLToPath(import.meta.url));

const [first, second, third, , , sixth, today] = RIBBON_WEEK as [
  string,
  string,
  string,
  string,
  string,
  string,
  string,
];

/** A week of selectable, unlogged days, with `changes` applied by date. */
function week(changes: Record<string, Partial<RibbonDay>> = {}): RibbonDay[] {
  return RIBBON_WEEK.map((date) => ({
    date,
    status: 'unlogged',
    selectable: true,
    band: 'none',
    isToday: date === today,
    ...changes[date],
  }));
}

async function ribbon(days: RibbonDay[], props: Record<string, unknown> = {}) {
  const rendered = await render(<tp-week-ribbon label={T.drinkWater} days={days} {...props} />);
  const events = { log: vi.fn(), retry: vi.fn(), select: vi.fn() };
  rendered.root.addEventListener('tpLog', (event) => events.log((event as CustomEvent).detail));
  rendered.root.addEventListener('tpRetry', events.retry);
  rendered.root.addEventListener('tpSelectDay', (event) => events.select((event as CustomEvent).detail));
  const dayButtons = () => [...rendered.root.querySelectorAll<HTMLButtonElement>('[role="radio"]')];
  const actions = () => rendered.root.querySelector<HTMLElement>('.actions');
  const action = (name: string) =>
    [...(actions()?.querySelectorAll('button') ?? [])].find((b) => b.textContent === name);
  const press = async (key: string) => {
    (document.activeElement ?? dayButtons().at(-1)!).dispatchEvent(
      new KeyboardEvent('keydown', { key, bubbles: true }),
    );
    await rendered.waitForChanges();
  };
  return { ...rendered, events, dayButtons, actions, action, press };
}

const named = (date: string, status: string): string =>
  `${formatWeekday(date, true)} ${formatDayAndMonth(date)}, ${status}`;

describe('tp-week-ribbon', () => {
  it('renders the seven days oldest first, today last and announced as today', async () => {
    const { dayButtons, root } = await ribbon(week());
    expect(dayButtons()).toHaveLength(RIBBON_WEEK.length);
    expect(root.querySelector('[role="radiogroup"]')?.getAttribute('aria-label')).toBe(T.drinkWater);
    const last = dayButtons().at(-1)!;
    expect(last.getAttribute('aria-current')).toBe('date');
    expect(last.getAttribute('aria-label')).toBe(`${named(today, 'not logged')}, Today`);
    expect(dayButtons()[0]!.getAttribute('aria-label')).toBe(named(first, 'not logged'));
  });

  it('draws each status with its own mark shape, never colour alone', async () => {
    const days = week({ [first]: { status: 'done' }, [second]: { status: 'missed' }, [third]: { selectable: false } });
    const { dayButtons } = await ribbon(days);
    const marks = dayButtons().map((b) => b.querySelector('svg')!);
    expect(marks[0]!.classList.contains('mark-done')).toBe(true);
    expect(marks[0]!.querySelectorAll('path')).toHaveLength(1);
    expect(marks[1]!.classList.contains('mark-missed')).toBe(true);
    expect(marks[1]!.querySelector('path')?.getAttribute('d')).not.toBe(
      marks[0]!.querySelector('path')?.getAttribute('d'),
    );
    expect(marks[2]!.classList.contains('mark-unavailable')).toBe(true);
    expect(marks.at(-1)!.classList.contains('mark-unlogged')).toBe(true);
    expect(marks.every((mark) => mark.getAttribute('aria-hidden') === 'true')).toBe(true);
    expect(dayButtons()[1]!.getAttribute('aria-label')).toBe(named(second, 'missed'));
  });

  it('marks the band start, middle and end of a run of done days', async () => {
    const days = week({ [first]: { band: 'start' }, [second]: { band: 'middle' }, [third]: { band: 'end' } });
    const { dayButtons } = await ribbon(days);
    const bands = dayButtons().map((b) => [...b.classList].find((c) => c.startsWith('band-')));
    expect(bands.slice(0, RIBBON_WEEK.indexOf(third) + 1)).toEqual(['band-start', 'band-middle', 'band-end']);
    expect(bands.at(-1)).toBe('band-none');
  });

  it('selects today by default, so Done and Missed show for it, named for the habit and day', async () => {
    const { dayButtons, actions, action } = await ribbon(week({ [today]: { status: 'done' } }));
    expect(dayButtons().at(-1)!.getAttribute('aria-checked')).toBe('true');
    expect(dayButtons().at(-1)!.tabIndex).toBe(0);
    expect(actions()?.getAttribute('aria-label')).toBe(`${T.drinkWater}, Today`);
    expect(action('Done')?.getAttribute('aria-pressed')).toBe('true');
    expect(action('Missed')?.getAttribute('aria-pressed')).toBe('false');
  });

  it('emits tpLog with the selected day and status', async () => {
    const { action, events } = await ribbon(week());
    action('Missed')!.click();
    expect(events.log).toHaveBeenCalledWith({ day: today, status: 'missed' });
  });

  it('selects another day on click, emitting tpSelectDay, and logs that day', async () => {
    const { dayButtons, actions, action, events, waitForChanges } = await ribbon(week());
    dayButtons()[0]!.click();
    await waitForChanges();
    expect(events.select).toHaveBeenCalledWith({ day: first });
    expect(dayButtons()[0]!.getAttribute('aria-checked')).toBe('true');
    expect(actions()?.getAttribute('aria-label')).toBe(
      `${T.drinkWater}, ${formatWeekday(first, true)} ${formatDayAndMonth(first)}`,
    );
    action('Done')!.click();
    expect(events.log).toHaveBeenCalledWith({ day: first, status: 'done' });
  });

  it('keeps a day it may not log reachable and announced, but never selected', async () => {
    const { dayButtons, actions, events, waitForChanges } = await ribbon(week({ [first]: { selectable: false } }));
    const day = dayButtons()[0]!;
    expect(day.getAttribute('aria-disabled')).toBe('true');
    expect(day.getAttribute('aria-label')).toBe(`${named(first, 'not logged')}, Not available`);
    day.click();
    await waitForChanges();
    expect(events.select).not.toHaveBeenCalled();
    expect(day.getAttribute('aria-checked')).toBe('false');
    expect(actions()?.getAttribute('aria-label')).toBe(`${T.drinkWater}, Today`);
  });

  it('disables the action row and the retry while a day is pending', async () => {
    const { action, root } = await ribbon(week(), { pendingDay: today, message: T.notSaved, canRetry: true });
    expect(action('Done')!.disabled).toBe(true);
    expect(action('Missed')!.disabled).toBe(true);
    expect(root.querySelector<HTMLButtonElement>('[role="alert"] button')!.disabled).toBe(true);
  });

  it('shows the message in an alert, with a retry that emits tpRetry when offered', async () => {
    const without = await ribbon(week(), { message: T.notSaved });
    expect(without.root.querySelector('[role="alert"]')?.textContent).toBe(T.notSaved);
    expect(without.root.querySelector('[role="alert"] button')).toBeNull();
    const { root, events } = await ribbon(week(), { message: T.notSaved, canRetry: true });
    const retry = root.querySelector<HTMLButtonElement>('[role="alert"] button')!;
    expect(retry.textContent).toBe('Retry');
    retry.click();
    expect(events.retry).toHaveBeenCalledTimes(1);
  });

  it('shows no alert without a message', async () => {
    const { root } = await ribbon(week());
    expect(root.querySelector('[role="alert"]')).toBeNull();
  });

  it('in read-only, announces every day as not available and offers no action row', async () => {
    const { dayButtons, actions, press, events } = await ribbon(week({ [today]: { status: 'done' } }), {
      readOnly: true,
    });
    expect(actions()).toBeNull();
    expect(dayButtons().every((b) => b.getAttribute('aria-disabled') === 'true')).toBe(true);
    expect(dayButtons().at(-1)!.getAttribute('aria-label')).toBe(`${named(today, 'done')}, Today, Not available`);
    dayButtons().at(-1)!.focus();
    await press('Home');
    expect(document.activeElement).toBe(dayButtons()[0]);
    expect(events.select).not.toHaveBeenCalled();
  });

  it('moves with the arrows, Home and End, stopping at the ends, and selects available days', async () => {
    const { dayButtons, press, events } = await ribbon(week({ [first]: { selectable: false } }));
    dayButtons().at(-1)!.focus();
    await press('ArrowRight');
    expect(document.activeElement).toBe(dayButtons().at(-1));
    await press('ArrowLeft');
    expect(document.activeElement).toBe(dayButtons()[RIBBON_WEEK.indexOf(sixth)]);
    expect(events.select).toHaveBeenLastCalledWith({ day: sixth });
    expect(dayButtons()[RIBBON_WEEK.indexOf(sixth)]!.tabIndex).toBe(0);
    expect(dayButtons().at(-1)!.tabIndex).toBe(-1);
    await press('Home');
    expect(document.activeElement).toBe(dayButtons()[0]);
    expect(events.select).toHaveBeenLastCalledWith({ day: sixth });
    await press('End');
    expect(document.activeElement).toBe(dayButtons().at(-1));
    expect(events.select).toHaveBeenLastCalledWith({ day: today });
  });

  it('selects the focused day with Enter', async () => {
    const { dayButtons, press, events } = await ribbon(week());
    dayButtons()[1]!.focus();
    await press('Enter');
    expect(events.select).toHaveBeenCalledWith({ day: second });
    expect(dayButtons()[1]!.getAttribute('aria-checked')).toBe('true');
  });

  it('animates only with the medium motion token, which reduced motion sets to 0ms', () => {
    const css = readFileSync(join(here, 'tp-week-ribbon.css'), 'utf8');
    const durations = [...css.matchAll(/transition[^;]*;/g)].flatMap(([rule]) =>
      [...rule.matchAll(/var\((--tp-motion-[a-z-]+)\)/g)].map((m) => m[1]),
    );
    expect(new Set(durations)).toEqual(new Set(['--tp-motion-duration-medium', '--tp-motion-easing']));
    const tokens = readFileSync(join(here, '..', '..', 'tokens', 'tokens.css'), 'utf8');
    expect(tokens).toMatch(/prefers-reduced-motion: reduce[\s\S]*--tp-motion-duration-medium: 0ms/);
  });
});
