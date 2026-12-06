// tp-trend-chart's plot (specs/006 research R14): gridlines, withheld bands, axis labels and the
// series as lines with markers or as grouped columns. It draws what it is given: a null value is a
// gap and a withheld point a hatched band, because the service decides both (FR-026, FR-028).
import { h, type FunctionalComponent, type VNode } from '@stencil/core';
import { formatShortDate } from '../../utils/dates';
import {
  CAPTION_ID,
  COLUMN_GAP,
  COLUMN_GROUP_SHARE,
  COLUMN_MARKER_LIFT,
  DATE_LABEL_INSET,
  HATCH,
  HATCH_ID,
  HATCH_ROTATION,
  MARGIN,
  MIN_MARKED_COLUMN,
  PLOT,
  VALUE_LABEL_GAP,
  VIEW,
} from './constants';
import { trendChartMessages as m } from './messages';
import { linePath, shapeFor, shapePath } from './paths';
import { hasValue, labelledDates, valueAxis, withUnit } from './scales';
import type { DrawnSeries, PlotProps } from './types';

/** The plot's SVG. */
export const Plot: FunctionalComponent<PlotProps> = ({ series, dates, kind, unit, max }) => {
  const values = series.flatMap((item) => item.points.filter(hasValue).map((point) => point.value));
  const { top, ticks } = valueAxis(max, values, unit === 'days');
  const band = PLOT.width / dates.length;
  const baseline = MARGIN.top + PLOT.height;
  const xCentre = (i: number): number => MARGIN.left + band * (i + 1 / 2);
  const y = (value: number): number => MARGIN.top + PLOT.height * (1 - Math.min(Math.max(value, 0), top) / top);
  const labelled = labelledDates(dates.length);
  const title = (item: DrawnSeries, date: string, value: number): string =>
    m.markerTitle(item.label, formatShortDate(date), withUnit(value, unit));
  const hatch = `url(#${HATCH_ID})`;

  // Columns: one slot per series inside each date's band.
  const groupWidth = band * COLUMN_GROUP_SHARE;
  const slot = groupWidth / series.length;
  const slotX = (i: number, k: number): number => MARGIN.left + band * i + (band - groupWidth) / 2 + slot * k;
  const withheld = (item: DrawnSeries, date: string): boolean => item.byDate.get(date)?.withheld === true;

  const bands =
    kind === 'line'
      ? dates.map((date, i) =>
          series.some((item) => withheld(item, date)) ? (
            <rect
              class="withheld"
              x={MARGIN.left + band * i}
              y={MARGIN.top}
              width={band}
              height={PLOT.height}
              fill={hatch}
            />
          ) : null,
        )
      : series.flatMap((item, k) =>
          dates.map((date, i) =>
            withheld(item, date) ? (
              <rect class="withheld" x={slotX(i, k)} y={MARGIN.top} width={slot} height={PLOT.height} fill={hatch} />
            ) : null,
          ),
        );

  const line = (item: DrawnSeries): VNode => {
    const d = linePath(item, dates, xCentre, y);
    const shape = shapeFor(item.colorIndex);
    return (
      <g class={`series series-${item.colorIndex}`} data-series={item.id}>
        {d === '' ? null : <path class="line" d={d} />}
        {dates.map((date, i) => {
          const point = item.byDate.get(date);
          return hasValue(point) ? (
            <path class={`marker ${shape}`} d={shapePath(shape, xCentre(i), y(point.value))}>
              <title>{title(item, date, point.value)}</title>
            </path>
          ) : null;
        })}
      </g>
    );
  };

  const columns = (item: DrawnSeries, k: number): VNode => {
    const shape = shapeFor(item.colorIndex);
    const width = Math.max(1, slot - COLUMN_GAP);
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
                <title>{title(item, date, point.value)}</title>
              </rect>
              {slot >= MIN_MARKED_COLUMN ? (
                <path class={`marker ${shape}`} d={shapePath(shape, x + width / 2, yTop - COLUMN_MARKER_LIFT)} />
              ) : null}
            </g>
          );
        })}
      </g>
    );
  };

  return (
    <svg
      part="plot"
      class={`plot kind-${kind}`}
      role="img"
      aria-labelledby={CAPTION_ID}
      viewBox={`0 0 ${VIEW.width} ${VIEW.height}`}
      preserveAspectRatio="xMidYMid meet"
    >
      <defs>
        <pattern
          id={HATCH_ID}
          width={HATCH.tile}
          height={HATCH.tile}
          patternUnits="userSpaceOnUse"
          patternTransform={HATCH_ROTATION}
        >
          <rect class="hatch" width={HATCH.stripe} height={HATCH.tile} />
        </pattern>
      </defs>
      <g class="gridlines">
        {ticks.map((tick) => (
          <line
            class={tick === 0 ? 'gridline baseline' : 'gridline'}
            x1={MARGIN.left}
            x2={MARGIN.left + PLOT.width}
            y1={y(tick)}
            y2={y(tick)}
          />
        ))}
      </g>
      <g class="withheld-bands">{bands}</g>
      <g class="value-labels">
        {ticks.map((tick) => (
          <text x={MARGIN.left - VALUE_LABEL_GAP} y={y(tick)}>
            {withUnit(tick, unit)}
          </text>
        ))}
      </g>
      <g class="date-labels">
        {dates.map((date, i) =>
          labelled.has(i) ? (
            <text x={xCentre(i)} y={VIEW.height - DATE_LABEL_INSET}>
              {formatShortDate(date)}
            </text>
          ) : null,
        )}
      </g>
      {kind === 'line' ? series.map(line) : series.map(columns)}
    </svg>
  );
};
