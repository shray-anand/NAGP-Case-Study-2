// tp-trend-chart's numbers (specs/006 research R14): the checked series, the value axis, the
// labelled dates and how a value is written. Pure, so the plot and the table share them.
import {
  AXIS_STEPS,
  DATE_LABELS,
  DECIMAL,
  EPSILON,
  MAX_FRACTION_DIGITS,
  MAX_SERIES,
  NICE_MULTIPLES,
  TICK_DECIMALS,
} from './constants';
import { trendChartMessages as m } from './messages';
import type { DrawnSeries, TrendPoint, TrendSeries, TrendUnit, ValueAxis, ValuedPoint } from './types';

/** "67", "2.5" in the browser's locale. */
function formatNumber(value: number): string {
  return value.toLocaleString(undefined, { maximumFractionDigits: MAX_FRACTION_DIGITS });
}

/** A value with its unit: "67%", "1 day", "4 days", "12". */
export function withUnit(value: number, unit: TrendUnit): string {
  const number = formatNumber(value);
  switch (unit) {
    case '%':
      return m.percent(number);
    case 'days':
      return m.days(value, number);
    default:
      return number;
  }
}

/** Whether a point has a figure to draw: not withheld, and a finite number. */
export function hasValue(point: TrendPoint | undefined): point is ValuedPoint {
  return (
    point !== undefined && point.withheld !== true && typeof point.value === 'number' && Number.isFinite(point.value)
  );
}

/** At most five series, each with a colour index from 1 to 5 and a list of points. */
export function drawnSeries(input: unknown): DrawnSeries[] {
  const series: TrendSeries[] = Array.isArray(input) ? input.slice(0, MAX_SERIES) : [];
  return series.map((item, position) => {
    const index = Number(item.colorIndex);
    const colorIndex = Number.isInteger(index) && index >= 1 && index <= MAX_SERIES ? index : position + 1;
    const points = Array.isArray(item.points) ? item.points : [];
    return { ...item, colorIndex, points, byDate: new Map(points.map((point) => [point.date, point])) };
  });
}

/** The smallest 1, 2, 2.5 or 5 times a power of ten that is at least `raw`; whole numbers only for days. */
function niceStep(raw: number, whole: boolean): number {
  if (!(raw > 0)) {
    return 1;
  }
  const power = DECIMAL ** Math.floor(Math.log10(raw));
  for (const multiple of NICE_MULTIPLES) {
    const step = multiple * power;
    if (step >= raw && (!whole || Number.isInteger(step))) {
      return step;
    }
  }
  return Math.max(1, DECIMAL * power);
}

/**
 * The value axis. A given `max` is the top; otherwise the highest value rounded up to a step. The
 * step aims at 4 or 5 gridlines including 0.
 */
export function valueAxis(max: number | undefined, values: number[], whole: boolean): ValueAxis {
  let top: number;
  let step: number;
  if (typeof max === 'number' && Number.isFinite(max) && max > 0) {
    top = max;
    step = niceStep(max / AXIS_STEPS, whole);
  } else {
    const highest = Math.max(0, ...values);
    step = niceStep(highest / AXIS_STEPS, whole);
    top = highest > 0 ? Math.ceil(highest / step - EPSILON) * step : AXIS_STEPS * step;
  }
  const ticks: number[] = [];
  for (let i = 0; i * step <= top + EPSILON; i++) {
    ticks.push(Number((i * step).toFixed(TICK_DECIMALS)));
  }
  return { top, ticks };
}

/** The indices of the dates that get a label: every date up to 8, else about one a week, ending on the last. */
export function labelledDates(count: number): Set<number> {
  const step = count <= DATE_LABELS.all ? 1 : count > DATE_LABELS.long ? DATE_LABELS.fortnight : DATE_LABELS.week;
  const indices = new Set<number>();
  for (let i = count - 1; i >= 0; i -= step) {
    indices.add(i);
  }
  return indices;
}
