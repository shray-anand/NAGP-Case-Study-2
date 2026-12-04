import { Component, Host, Prop, State, h } from '@stencil/core';
import { formatDate, formatShortDate } from '../../utils/dates';

export type TrendChartKind = 'line' | 'bar';
export type TrendChartState = 'ready' | 'loading' | 'empty' | 'unavailable';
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

/** A series after the props are checked: a colour index from 1 to 5 and a list of points. */
interface DrawnSeries extends TrendSeries {
  byDate: Map<string, TrendPoint>;
}

type Shape = 'circle' | 'square' | 'triangle' | 'diamond' | 'cross';

const STATES: readonly TrendChartState[] = ['ready', 'loading', 'empty', 'unavailable'];
const KINDS: readonly TrendChartKind[] = ['line', 'bar'];
const UNITS: readonly TrendUnit[] = ['%', 'days', ''];

/** The marker shape per colour index, so colour is never the only signal. */
const SHAPES: readonly Shape[] = ['circle', 'square', 'triangle', 'diamond', 'cross'];

/** The most series one chart draws. */
const MAX_SERIES = 5;

/** The drawing's own coordinates; the SVG scales to the host's width. */
const VIEW_WIDTH = 640;
const VIEW_HEIGHT = 260;
const MARGIN = { top: 12, right: 24, bottom: 32, left: 64 };
const PLOT_WIDTH = VIEW_WIDTH - MARGIN.left - MARGIN.right;
const PLOT_HEIGHT = VIEW_HEIGHT - MARGIN.top - MARGIN.bottom;

/** Columns narrower than this carry no marker: the shapes would overlap. The table has every value. */
const MIN_MARKED_COLUMN = 8;

/** Shared ids inside the shadow root. */
const CAPTION_ID = 'caption';
const TABLE_ID = 'values';
const HATCH_ID = 'withheld-hatch';
const LEGEND_HATCH_ID = 'withheld-hatch-legend';

/** "67", "2.5" in the browser's locale. */
function formatNumber(value: number): string {
  return value.toLocaleString(undefined, { maximumFractionDigits: 2 });
}

/** A value with its unit: "67%", "1 day", "4 days", "12". */
function withUnit(value: number, unit: TrendUnit): string {
  const number = formatNumber(value);
  switch (unit) {
    case '%':
      return `${number}%`;
    case 'days':
      return value === 1 ? '1 day' : `${number} days`;
    default:
      return number;
  }
}

/** Whether a point has a figure to draw: not withheld, and a finite number. */
function hasValue(point: TrendPoint | undefined): point is TrendPoint & { value: number } {
  return point !== undefined && point.withheld !== true && typeof point.value === 'number' && Number.isFinite(point.value);
}

/** The smallest 1, 2, 2.5 or 5 times a power of ten that is at least `raw`; whole numbers only for days. */
function niceStep(raw: number, whole: boolean): number {
  if (!(raw > 0)) {
    return 1;
  }
  const power = 10 ** Math.floor(Math.log10(raw));
  for (const multiple of [1, 2, 2.5, 5, 10]) {
    const step = multiple * power;
    if (step >= raw && (!whole || Number.isInteger(step))) {
      return step;
    }
  }
  return Math.max(1, 10 * power);
}

/**
 * The value axis: its top and its gridline values. A given `max` is the top; otherwise the highest
 * value rounded up to a step. The step aims at 4 or 5 gridlines including 0.
 */
function valueAxis(max: number | undefined, values: number[], whole: boolean): { top: number; ticks: number[] } {
  let top: number;
  let step: number;
  if (typeof max === 'number' && Number.isFinite(max) && max > 0) {
    top = max;
    step = niceStep(max / 4, whole);
  } else {
    const highest = Math.max(0, ...values);
    step = niceStep(highest / 4, whole);
    top = highest > 0 ? Math.ceil(highest / step - 1e-9) * step : 4 * step;
  }
  const ticks: number[] = [];
  for (let i = 0; i * step <= top + 1e-9; i++) {
    ticks.push(Number((i * step).toFixed(6)));
  }
  return { top, ticks };
}

/** The indices of the dates that get a label: every date up to 8, else about one a week, ending on the last. */
function labelledDates(count: number): Set<number> {
  const step = count <= 8 ? 1 : count > 70 ? 14 : 7;
  const indices = new Set<number>();
  for (let i = count - 1; i >= 0; i -= step) {
    indices.add(i);
  }
  return indices;
}

/** An SVG path for a marker shape of about 11 units across, centred on (x, y). */
function shapePath(shape: Shape, x: number, y: number): string {
  const r = 5.5;
  switch (shape) {
    case 'square':
      return `M${x - 4.5} ${y - 4.5}h9v9h-9Z`;
    case 'triangle':
      return `M${x} ${y - r}L${x + r} ${y + 4.5}L${x - r} ${y + 4.5}Z`;
    case 'diamond':
      return `M${x} ${y - 6.5}L${x + 6.5} ${y}L${x} ${y + 6.5}L${x - 6.5} ${y}Z`;
    case 'cross': {
      // A plus sign turned 45 degrees.
      const arm = 1.9;
      const plus: Array<[number, number]> = [
        [-arm, -r], [arm, -r], [arm, -arm], [r, -arm], [r, arm], [arm, arm],
        [arm, r], [-arm, r], [-arm, arm], [-r, arm], [-r, -arm], [-arm, -arm],
      ];
      const turn = Math.SQRT1_2;
      return `${plus
        .map(([px, py], i) => `${i === 0 ? 'M' : 'L'}${(x + (px - py) * turn).toFixed(2)} ${(y + (px + py) * turn).toFixed(2)}`)
        .join('')}Z`;
    }
    default:
      return `M${x - 5} ${y}a5 5 0 1 0 10 0a5 5 0 1 0 -10 0Z`;
  }
}

/** The shape that goes with a colour index (1–5). */
function shapeFor(colorIndex: number): Shape {
  return SHAPES[colorIndex - 1] ?? 'circle';
}

/**
 * One to five series over the same dates as a line chart or grouped columns (specs/006-insights-
 * manager-view contracts/ui-components.md, research R14). It draws what it is given and never
 * computes, suppresses or fills anything: a null value is a gap and a withheld point is a hatched
 * band, because the service decides both (FR-026, FR-028). Series differ by colour and by marker
 * shape, and a "Show values" table gives every figure as text (FR-027).
 */
@Component({
  tag: 'tp-trend-chart',
  styleUrl: 'tp-trend-chart.css',
  shadow: true,
})
export class TpTrendChart {
  /** The chart's visible title and accessible name, for example "Completion rate, last 30 days". */
  @Prop() caption: string = '';

  /** The series to draw, in legend order. Set as a property. */
  @Prop() series: TrendSeries[] = [];

  /** Lines with point markers, or grouped columns. */
  @Prop() kind: TrendChartKind = 'line';

  /** The top of the value axis. Absent: the highest value rounded up to a step. Percentages pass 100. */
  @Prop() max?: number;

  /** Appended to axis labels, marker titles and table values ("67%", "4 days"). */
  @Prop() unit: TrendUnit = '';

  /** What to show: the chart, a loading text, the empty text, or that the chart can't be read. */
  @Prop() state: TrendChartState = 'ready';

  /** The `empty` state's text. */
  @Prop() emptyText: string = 'Nothing to show yet.';

  /** The legend entry and table text for withheld points. */
  @Prop() withheldText: string = 'Not enough contributors';

  /** Whether the values table is shown. */
  @State() valuesShown = false;

  private toggleValues = () => {
    this.valuesShown = !this.valuesShown;
  };

  /** The series to draw: at most five, each with a colour index from 1 to 5 and a list of points. */
  private drawnSeries(): DrawnSeries[] {
    const series = Array.isArray(this.series) ? this.series.slice(0, MAX_SERIES) : [];
    return series.map((item, position) => {
      const index = Number(item.colorIndex);
      const colorIndex = Number.isInteger(index) && index >= 1 && index <= MAX_SERIES ? index : position + 1;
      const points = Array.isArray(item.points) ? item.points : [];
      return { ...item, colorIndex, points, byDate: new Map(points.map((point) => [point.date, point])) };
    });
  }

  /** The value of a point as text: the figure with its unit, the withheld text, or "No entries". */
  private cellText(point: TrendPoint | undefined): string {
    if (point?.withheld === true) {
      return this.withheldText;
    }
    return hasValue(point) ? withUnit(point.value, this.unit) : 'No entries';
  }

  private plot(series: DrawnSeries[], dates: string[], kind: TrendChartKind, unit: TrendUnit) {
    const values = series.flatMap((item) => item.points.filter(hasValue).map((point) => point.value));
    const { top, ticks } = valueAxis(this.max, values, unit === 'days');
    const band = PLOT_WIDTH / dates.length;
    const baseline = MARGIN.top + PLOT_HEIGHT;
    const xCentre = (i: number) => MARGIN.left + band * (i + 0.5);
    const y = (value: number) => MARGIN.top + PLOT_HEIGHT * (1 - Math.min(Math.max(value, 0), top) / top);
    const labelled = labelledDates(dates.length);
    const markerTitle = (item: DrawnSeries, date: string, value: number) =>
      `${item.label}, ${formatShortDate(date)}: ${withUnit(value, unit)}`;

    // Columns: one slot per series inside each date's band.
    const groupWidth = band * 0.8;
    const slot = groupWidth / series.length;
    const slotX = (i: number, k: number) => MARGIN.left + band * i + (band - groupWidth) / 2 + slot * k;

    const bands =
      kind === 'line'
        ? dates
            .map((date, i) =>
              series.some((item) => item.byDate.get(date)?.withheld === true) ? (
                <rect class="withheld" x={MARGIN.left + band * i} y={MARGIN.top} width={band} height={PLOT_HEIGHT} fill={`url(#${HATCH_ID})`} />
              ) : null,
            )
        : series.flatMap((item, k) =>
            dates.map((date, i) =>
              item.byDate.get(date)?.withheld === true ? (
                <rect class="withheld" x={slotX(i, k)} y={MARGIN.top} width={slot} height={PLOT_HEIGHT} fill={`url(#${HATCH_ID})`} />
              ) : null,
            ),
          );

    const data =
      kind === 'line'
        ? series.map((item) => {
            let d = '';
            let drawing = false;
            dates.forEach((date, i) => {
              const point = item.byDate.get(date);
              if (hasValue(point)) {
                d += `${drawing ? 'L' : 'M'}${xCentre(i).toFixed(2)} ${y(point.value).toFixed(2)}`;
                drawing = true;
              } else {
                drawing = false;
              }
            });
            const shape = shapeFor(item.colorIndex);
            return (
              <g class={`series series-${item.colorIndex}`} data-series={item.id}>
                {d === '' ? null : <path class="line" d={d} />}
                {dates.map((date, i) => {
                  const point = item.byDate.get(date);
                  return hasValue(point) ? (
                    <path class={`marker ${shape}`} d={shapePath(shape, xCentre(i), y(point.value))}>
                      <title>{markerTitle(item, date, point.value)}</title>
                    </path>
                  ) : null;
                })}
              </g>
            );
          })
        : series.map((item, k) => {
            const shape = shapeFor(item.colorIndex);
            const width = Math.max(1, slot - 2);
            return (
              <g class={`series series-${item.colorIndex}`} data-series={item.id}>
                {dates.map((date, i) => {
                  const point = item.byDate.get(date);
                  if (!hasValue(point)) {
                    return null;
                  }
                  const x = slotX(i, k) + (slot - width) / 2;
                  const yTop = y(point.value);
                  return (
                    <g class="column-group">
                      <rect class="column" x={x} y={yTop} width={width} height={baseline - yTop}>
                        <title>{markerTitle(item, date, point.value)}</title>
                      </rect>
                      {slot >= MIN_MARKED_COLUMN ? <path class={`marker ${shape}`} d={shapePath(shape, x + width / 2, yTop - 8)} /> : null}
                    </g>
                  );
                })}
              </g>
            );
          });

    return (
      <svg
        part="plot"
        class={`plot kind-${kind}`}
        role="img"
        aria-labelledby={CAPTION_ID}
        viewBox={`0 0 ${VIEW_WIDTH} ${VIEW_HEIGHT}`}
        preserveAspectRatio="xMidYMid meet"
      >
        <defs>
          <pattern id={HATCH_ID} width="8" height="8" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
            <rect class="hatch" width="3" height="8" />
          </pattern>
        </defs>
        <g class="gridlines">
          {ticks.map((tick) => (
            <line class={tick === 0 ? 'gridline baseline' : 'gridline'} x1={MARGIN.left} x2={MARGIN.left + PLOT_WIDTH} y1={y(tick)} y2={y(tick)} />
          ))}
        </g>
        <g class="withheld-bands">{bands}</g>
        <g class="value-labels">
          {ticks.map((tick) => (
            <text x={MARGIN.left - 8} y={y(tick)}>
              {withUnit(tick, unit)}
            </text>
          ))}
        </g>
        <g class="date-labels">
          {dates.map((date, i) =>
            labelled.has(i) ? (
              <text x={xCentre(i)} y={VIEW_HEIGHT - 10}>
                {formatShortDate(date)}
              </text>
            ) : null,
          )}
        </g>
        {data}
      </svg>
    );
  }

  private legend(series: DrawnSeries[], kind: TrendChartKind, anyWithheld: boolean) {
    return (
      <ul part="legend" class="legend">
        {series.map((item) => {
          const shape = shapeFor(item.colorIndex);
          return (
            <li class="legend-item" data-series={item.id}>
              <svg class={`swatch series-${item.colorIndex}`} viewBox="0 0 24 14" aria-hidden="true">
                {kind === 'line' ? <line class="line" x1="0" y1="7" x2="24" y2="7" /> : <rect class="column" x="4" y="0" width="16" height="14" />}
                {kind === 'line' ? <path class={`marker ${shape}`} d={shapePath(shape, 12, 7)} /> : null}
              </svg>
              <span class="label">{item.label}</span>
            </li>
          );
        })}
        {anyWithheld ? (
          <li class="legend-item withheld-entry">
            <svg class="swatch" viewBox="0 0 24 14" aria-hidden="true">
              <defs>
                <pattern id={LEGEND_HATCH_ID} width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
                  <rect class="hatch" width="2.5" height="6" />
                </pattern>
              </defs>
              <rect class="withheld" x="0" y="0" width="24" height="14" fill={`url(#${LEGEND_HATCH_ID})`} />
            </svg>
            <span class="label">{this.withheldText}</span>
          </li>
        ) : null}
      </ul>
    );
  }

  private valuesTable(series: DrawnSeries[], dates: string[]) {
    return (
      <table part="values-table" class="values" id={TABLE_ID} hidden={!this.valuesShown}>
        <caption>{this.caption}</caption>
        <thead>
          <tr>
            <th scope="col">Date</th>
            {series.map((item) => (
              <th scope="col">{item.label}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {dates.map((date) => (
            <tr>
              <th scope="row">{formatDate(date)}</th>
              {series.map((item) => {
                const point = item.byDate.get(date);
                const kind = point?.withheld === true ? 'withheld' : hasValue(point) ? 'value' : 'no-entries';
                return <td class={kind}>{this.cellText(point)}</td>;
              })}
            </tr>
          ))}
        </tbody>
      </table>
    );
  }

  render() {
    const kind = KINDS.includes(this.kind) ? this.kind : 'line';
    const unit = UNITS.includes(this.unit) ? this.unit : '';
    const series = this.drawnSeries();
    const dates = (series[0]?.points ?? []).map((point) => point.date);
    let state = STATES.includes(this.state) ? this.state : 'ready';
    if (state === 'ready' && dates.length === 0) {
      state = 'empty';
    }

    let message: string | null = null;
    if (state === 'loading') {
      message = 'Loading chart…';
    } else if (state === 'unavailable') {
      message = 'Chart temporarily unavailable';
    } else if (state === 'empty') {
      message = this.emptyText;
    }

    const anyWithheld = series.some((item) => item.points.some((point) => point.withheld === true));

    return (
      <Host>
        <figure part="chart" class={`chart ${state}`}>
          <figcaption id={CAPTION_ID} class="caption">
            {this.caption}
          </figcaption>
          {message !== null ? (
            <p class={`message ${state}`}>{message}</p>
          ) : (
            [
              this.plot(series, dates, kind, unit),
              this.legend(series, kind, anyWithheld),
              <button
                type="button"
                part="values-toggle"
                class="values-toggle"
                aria-expanded={this.valuesShown ? 'true' : 'false'}
                aria-controls={TABLE_ID}
                onClick={this.toggleValues}
              >
                Show values
              </button>,
              this.valuesTable(series, dates),
            ]
          )}
        </figure>
      </Host>
    );
  }
}
