// tp-trend-chart's SVG paths (specs/006 research R14): the marker shapes and a series' line, which
// breaks at every date without a figure.
import { MARKER, PATH_DECIMALS, SHAPES } from './constants';
import { hasValue } from './scales';
import type { DrawnSeries, Shape } from './types';

/** The shape that goes with a colour index (1–5). */
export function shapeFor(colorIndex: number): Shape {
  return SHAPES[colorIndex - 1] ?? 'circle';
}

/** A plus sign turned 45 degrees, centred on (x, y). */
function crossPath(x: number, y: number): string {
  const { radius: r, arm } = MARKER;
  const plus: Array<[number, number]> = [
    [-arm, -r],
    [arm, -r],
    [arm, -arm],
    [r, -arm],
    [r, arm],
    [arm, arm],
    [arm, r],
    [-arm, r],
    [-arm, arm],
    [-r, arm],
    [-r, -arm],
    [-arm, -arm],
  ];
  const turn = Math.SQRT1_2;
  const point = ([px, py]: [number, number], i: number): string =>
    `${i === 0 ? 'M' : 'L'}${(x + (px - py) * turn).toFixed(PATH_DECIMALS)} ${(y + (px + py) * turn).toFixed(PATH_DECIMALS)}`;
  return `${plus.map(point).join('')}Z`;
}

/** An SVG path for a marker shape of about 11 units across, centred on (x, y). */
export function shapePath(shape: Shape, x: number, y: number): string {
  const { radius: r, square: s, diamond: d, circle: c } = MARKER;
  switch (shape) {
    case 'square':
      return `M${x - s} ${y - s}h${s * 2}v${s * 2}h${-s * 2}Z`;
    case 'triangle':
      return `M${x} ${y - r}L${x + r} ${y + s}L${x - r} ${y + s}Z`;
    case 'diamond':
      return `M${x} ${y - d}L${x + d} ${y}L${x} ${y + d}L${x - d} ${y}Z`;
    case 'cross':
      return crossPath(x, y);
    default:
      return `M${x - c} ${y}a${c} ${c} 0 1 0 ${c * 2} 0a${c} ${c} 0 1 0 ${-c * 2} 0Z`;
  }
}

/** A series' line through its dates, lifted at every gap; empty when it has no figure. */
export function linePath(
  series: DrawnSeries,
  dates: readonly string[],
  x: (index: number) => number,
  y: (value: number) => number,
): string {
  let d = '';
  let drawing = false;
  dates.forEach((date, i) => {
    const point = series.byDate.get(date);
    if (hasValue(point)) {
      d += `${drawing ? 'L' : 'M'}${x(i).toFixed(PATH_DECIMALS)} ${y(point.value).toFixed(PATH_DECIMALS)}`;
      drawing = true;
    } else {
      drawing = false;
    }
  });
  return d;
}
