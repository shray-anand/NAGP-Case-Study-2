// The week ribbon's pure helpers (R3): which day is selected, and how a day is named and announced.
import { formatDayAndMonth, formatWeekday } from '../../utils/dates';
import { weekRibbonMessages as messages } from './messages';
import type { AnnouncementText, RibbonDay } from './types';

/** The selected day's index: the chosen day, else today, else the last day. */
export function selectedIndex(days: readonly RibbonDay[], chosen: string | null): number {
  const index = days.findIndex((day) => day.date === chosen);
  if (index >= 0) {
    return index;
  }
  const today = days.findIndex((day) => day.isToday);
  return today >= 0 ? today : days.length - 1;
}

/** The day as the action row names it: "Today", or "Monday 30 November". */
export function dayName(day: RibbonDay, today: string): string {
  return day.isToday ? today : `${formatWeekday(day.date, true)} ${formatDayAndMonth(day.date)}`;
}

/** "Monday 30 November, done", with today's and the unavailable note added when they apply. */
export function announce(day: RibbonDay, available: boolean, text: AnnouncementText): string {
  let result = messages.day(formatWeekday(day.date, true), formatDayAndMonth(day.date), text.statuses[day.status]);
  if (day.isToday) {
    result = messages.withNote(result, text.today);
  }
  return available ? result : messages.withNote(result, text.unavailable);
}
