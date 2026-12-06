// tp-trend-chart's types (contracts/ui-components.md: the public ones unchanged since specs/006).

/** Lines with point markers, or grouped columns. */
export type TrendChartKind = 'line' | 'bar';

/** What the chart shows: the chart, a loading text, the empty text, or that it can't be read. */
export type TrendChartState = 'ready' | 'loading' | 'empty' | 'unavailable';

/** Appended to axis labels, marker titles and table values. */
export type TrendUnit = '%' | 'days' | '';

/**
 * One date's figure. `value` is null when there were no entries; `withheld` is true when the
 * service hid the figure to protect individuals, and then `value` is null too (FR-026, FR-028).
 */
export interface TrendPoint {
  /** `YYYY-MM-DD`. */
  date: string;
  value: number | null;
  withheld?: boolean;
}

/**
 * One line (or one column per date). `colorIndex` 1–5 picks `--tp-color-trend-<n>` and the marker
 * shape, so an activity type keeps its colour and shape everywhere. Every series has the same
 * dates, in date order.
 */
export interface TrendSeries {
  id: string;
  label: string;
  colorIndex: number;
  points: TrendPoint[];
}

/** A series after the props are checked: a colour index from 1 to 5, a list of points, by date. */
export interface DrawnSeries extends TrendSeries {
  byDate: Map<string, TrendPoint>;
}

/** A point with a figure to draw. */
export type ValuedPoint = TrendPoint & { value: number };

/** A marker's shape: each colour index has its own, so colour is never the only signal. */
export type Shape = 'circle' | 'square' | 'triangle' | 'diamond' | 'cross';

/** The value axis: its top and its gridline values. */
export interface ValueAxis {
  top: number;
  ticks: number[];
}

/** What the plot draws, already checked by the component. */
export interface PlotProps {
  series: DrawnSeries[];
  dates: string[];
  kind: TrendChartKind;
  unit: TrendUnit;
  max: number | undefined;
}

/** What the legend lists. */
export interface LegendProps {
  series: DrawnSeries[];
  kind: TrendChartKind;
  withheldText: string | null;
}

/** What the values table lists. */
export interface ValuesTableProps {
  series: DrawnSeries[];
  dates: string[];
  caption: string;
  hidden: boolean;
  cellText: (point: TrendPoint | undefined) => string;
}
