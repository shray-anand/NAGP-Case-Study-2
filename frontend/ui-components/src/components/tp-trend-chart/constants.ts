// tp-trend-chart's options and geometry (specs/006 research R14). The plot is drawn in its own
// coordinates and the SVG scales to the host's width.
import type { Shape, TrendChartKind, TrendChartState, TrendUnit } from './types';

/** The states, kinds and units the chart knows; anything else falls back to the first. */
export const CHART_STATES: readonly TrendChartState[] = ['ready', 'loading', 'empty', 'unavailable'];
export const KINDS: readonly TrendChartKind[] = ['line', 'bar'];
export const UNITS: readonly TrendUnit[] = ['%', 'days', ''];

/** The marker shape per colour index (1–5). */
export const SHAPES: readonly Shape[] = ['circle', 'square', 'triangle', 'diamond', 'cross'];

/** The most series one chart draws. */
export const MAX_SERIES = 5;

/** The drawing's size and the plot's margins inside it. */
export const VIEW = { width: 640, height: 260 } as const;
export const MARGIN = { top: 12, right: 24, bottom: 32, left: 64 } as const;
export const PLOT = {
  width: VIEW.width - MARGIN.left - MARGIN.right,
  height: VIEW.height - MARGIN.top - MARGIN.bottom,
} as const;

/** Where the axis labels sit: left of the plot, and above the drawing's bottom edge. */
export const VALUE_LABEL_GAP = 8;
export const DATE_LABEL_INSET = 10;

/** The value axis aims at this many steps above 0. */
export const AXIS_STEPS = 4;

/** A step is one of these times a power of ten. */
export const NICE_MULTIPLES: readonly number[] = [1, 2, 2.5, 5, 10];

/** The base of the step's power. */
export const DECIMAL = 10;

/** Allowance for floating-point error when comparing axis values. */
export const EPSILON = 1e-9;

/** Decimals kept in a tick value and in a path coordinate. */
export const TICK_DECIMALS = 6;
export const PATH_DECIMALS = 2;

/** Date labels: every date up to `all`, else one every `week` dates, or every `fortnight` past `long`. */
export const DATE_LABELS = { all: 8, long: 70, week: 7, fortnight: 14 } as const;

/** Columns: the share of a date's band they fill, the gap between them and the marker's lift. */
export const COLUMN_GROUP_SHARE = 0.8;
export const COLUMN_GAP = 2;
export const COLUMN_MARKER_LIFT = 8;

/** Columns narrower than this carry no marker: the shapes would overlap. The table has every value. */
export const MIN_MARKED_COLUMN = 8;

/** Marker geometry, about 11 units across: the radius and the half-widths of the other shapes. */
export const MARKER = { radius: 5.5, circle: 5, square: 4.5, diamond: 6.5, arm: 1.9 } as const;

/** The withheld hatch in the plot and in the legend: tile size and stripe width. */
export const HATCH = { tile: 8, stripe: 3 } as const;
export const LEGEND_HATCH = { tile: 6, stripe: 2.5 } as const;
export const HATCH_ROTATION = 'rotate(45)';

/** The legend swatch: view box, its centre line and the column's inset. */
export const SWATCH = { width: 24, height: 14, columnInset: 4, columnWidth: 16 } as const;

/** Shared ids inside the shadow root. */
export const CAPTION_ID = 'caption';
export const TABLE_ID = 'values';
export const HATCH_ID = 'withheld-hatch';
export const LEGEND_HATCH_ID = 'withheld-hatch-legend';

/** Up to this many decimals in a shown value. */
export const MAX_FRACTION_DIGITS = 2;
