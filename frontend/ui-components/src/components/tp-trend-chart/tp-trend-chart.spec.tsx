// tp-trend-chart behaviour (specs/006-insights-manager-view contracts/ui-components.md, research R14).
import { describe, expect, h, it, render } from '@stencil/vitest';
import {
  CLOSE_DIGITS,
  ISO_DATE_LENGTH,
  LONG_RANGE_DAYS,
  LONG_RANGE_START,
  MAX_SERIES,
  MS_PER_DAY,
  SIX_COLOUR_INDEXES,
  TREND_DATES,
  TREND_VALUES,
  URL_PREFIX_LENGTH,
} from '../../tests/constants';
import type { TrendChartSpecProps } from '../../tests/types';
import type { TrendChartKind, TrendChartState, TrendPoint, TrendSeries, TrendUnit } from './types';

/** A series over TREND_DATES with the given values; 'w' marks a withheld point. */
const series = (
  id: string,
  colorIndex: number,
  values: ReadonlyArray<number | null | 'w'>,
  label = `Series ${id}`,
): TrendSeries => ({
  id,
  label,
  colorIndex,
  points: values.map((value, i): TrendPoint =>
    value === 'w' ? { date: TREND_DATES[i]!, value: null, withheld: true } : { date: TREND_DATES[i]!, value },
  ),
});

async function chart(props: TrendChartSpecProps): Promise<{ shadow: ShadowRoot; waitForChanges: () => Promise<void> }> {
  // Unknown kinds, units and states are passed on purpose, to check the fallbacks.
  const result = await render(
    <tp-trend-chart
      caption={props.caption ?? 'Completion rate, last 30 days'}
      series={props.series}
      kind={props.kind as TrendChartKind}
      max={props.max}
      unit={props.unit as TrendUnit}
      state={props.state as TrendChartState}
      emptyText={props.emptyText}
      withheldText={props.withheldText}
    />,
  );
  return { shadow: (result.root as HTMLElement).shadowRoot!, waitForChanges: result.waitForChanges };
}

const short = (date: string) =>
  new Date(`${date}T00:00:00Z`).toLocaleDateString(undefined, { day: 'numeric', month: 'short', timeZone: 'UTC' });
const long = (date: string) =>
  new Date(`${date}T00:00:00Z`).toLocaleDateString(undefined, {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  });

const text = (element: Element | null | undefined) => (element?.textContent ?? '').replace(/\s+/g, ' ').trim();
const texts = (elements: Iterable<Element>) => [...elements].map((element) => text(element));

/** The number of separate runs ("M" commands) in a line's path. */
const runs = (path: Element | null) => (path?.getAttribute('d')?.match(/M/g) ?? []).length;

/** The body rows of the values table, as cell texts. */
const tableRows = (shadow: ShadowRoot) =>
  [...shadow.querySelectorAll('table tbody tr')].map((row) => texts(row.querySelectorAll('th, td')));

describe('tp-trend-chart lines', () => {
  it('draws a line chart by default: one line and one marker per value for each series', async () => {
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.tens), series('b', 2, TREND_VALUES.fiveToEight)],
    });
    expect(shadow.querySelector('svg.plot')?.classList.contains('kind-line')).toBe(true);
    // The kind class must not reuse a mark class (.line), or the line's stroke styles bleed into the axis text.
    expect(shadow.querySelector('svg.plot')?.classList.contains('line')).toBe(false);
    const groups = [...shadow.querySelectorAll('svg.plot g.series')];
    expect(groups.map((group) => group.getAttribute('data-series'))).toEqual(['a', 'b']);
    for (const group of groups) {
      expect(group.querySelectorAll('path.line').length).toBe(1);
      expect(group.querySelectorAll('path.marker').length).toBe(TREND_DATES.length);
      expect(runs(group.querySelector('path.line'))).toBe(1);
    }
    expect(shadow.querySelector('rect.column')).toBeNull();
  });

  it('breaks the line at a null value and draws no marker there', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.tensWithGap)] });
    const group = shadow.querySelector('g.series')!;
    expect(runs(group.querySelector('path.line'))).toBe(2);
    expect(group.querySelectorAll('path.marker').length).toBe(TREND_DATES.length - 1);
    expect(shadow.querySelector('rect.withheld')).toBeNull();
  });

  it('draws no line at all for a series without values, but keeps it in the legend', async () => {
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.counting), series('b', 2, TREND_VALUES.allGaps)],
    });
    const groups = shadow.querySelectorAll('g.series');
    expect(groups[1]!.querySelector('path.line')).toBeNull();
    expect(groups[1]!.querySelector('path.marker')).toBeNull();
    expect(texts(shadow.querySelectorAll('.legend .label'))).toEqual(['Series a', 'Series b']);
  });

  it('titles every marker with the series, the short date and the value with its unit', async () => {
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.percentWithGap, 'Exercise')],
      unit: '%',
      max: 100,
    });
    const titles = texts(shadow.querySelectorAll('path.marker title'));
    expect(titles).toEqual([
      `Exercise, ${short(TREND_DATES[0]!)}: 67%`,
      `Exercise, ${short(TREND_DATES[2]!)}: 70%`,
      `Exercise, ${short(TREND_DATES.at(-1)!)}: 4%`,
    ]);
  });

  it('gives each series the shape of its colour index, whatever the order', async () => {
    const [first, second, third, fourth, fifth] = SIX_COLOUR_INDEXES;
    const { shadow } = await chart({
      series: [
        series('e', fifth!, TREND_VALUES.flat),
        series('a', first!, TREND_VALUES.flat),
        series('c', third!, TREND_VALUES.flat),
        series('b', second!, TREND_VALUES.flat),
        series('d', fourth!, TREND_VALUES.flat),
      ],
    });
    const groups = [...shadow.querySelectorAll('svg.plot g.series')];
    expect(
      groups.map((group) => (group.getAttribute('class') ?? '').split(' ').find((name) => name.startsWith('series-'))),
    ).toEqual(['series-5', 'series-1', 'series-3', 'series-2', 'series-4']);
    const shapes = groups.map((group) =>
      (group.querySelector('path.marker')!.getAttribute('class') ?? '').split(' ').find((name) => name !== 'marker'),
    );
    expect(shapes).toEqual(['cross', 'circle', 'triangle', 'square', 'diamond']);
  });

  it('draws at most five series', async () => {
    const many = SIX_COLOUR_INDEXES.map((index, i) => series(`s${i}`, index, TREND_VALUES.counting));
    const { shadow } = await chart({ series: many });
    expect(shadow.querySelectorAll('svg.plot g.series').length).toBe(MAX_SERIES);
    expect(shadow.querySelectorAll('.legend .legend-item').length).toBe(MAX_SERIES);
  });

  it('falls back to the series position for an out-of-range colour index', async () => {
    const outOfRange = 9;
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.counting), series('b', outOfRange, TREND_VALUES.counting)],
    });
    expect(shadow.querySelectorAll('svg.plot g.series')[1]!.classList.contains('series-2')).toBe(true);
  });
});

describe('tp-trend-chart columns', () => {
  it('draws one column per value for kind "bar", none for a null value, and no lines', async () => {
    const { shadow } = await chart({
      kind: 'bar',
      series: [series('a', 1, TREND_VALUES.tensGapEndingAtZero), series('b', 2, TREND_VALUES.counting)],
      unit: '%',
      max: 100,
    });
    expect(shadow.querySelector('svg.plot')?.classList.contains('kind-bar')).toBe(true);
    const groups = shadow.querySelectorAll('svg.plot g.series');
    expect(groups[0]!.querySelectorAll('rect.column').length).toBe(TREND_DATES.length - 1);
    expect(groups[1]!.querySelectorAll('rect.column').length).toBe(TREND_DATES.length);
    expect(shadow.querySelector('svg.plot path.line')).toBeNull();
    expect(texts(groups[0]!.querySelectorAll('rect.column title'))).toEqual([
      `Series a, ${short(TREND_DATES[0]!)}: 10%`,
      `Series a, ${short(TREND_DATES[2]!)}: 30%`,
      `Series a, ${short(TREND_DATES.at(-1)!)}: 0%`,
    ]);
  });

  it('makes a column as tall as its share of max', async () => {
    const { shadow } = await chart({ kind: 'bar', series: [series('a', 1, TREND_VALUES.halving)], max: 100 });
    const heights = [...shadow.querySelectorAll('rect.column')].map((rect) => Number(rect.getAttribute('height')));
    const quarter = 4;
    expect(heights[1]).toBeCloseTo(heights[0]! / 2, CLOSE_DIGITS);
    expect(heights[2]).toBeCloseTo(heights[0]! / quarter, CLOSE_DIGITS);
    expect(heights[TREND_DATES.length - 1]).toBe(0);
  });

  it('hatches only the withheld series slot of a date', async () => {
    const { shadow } = await chart({
      kind: 'bar',
      series: [series('a', 1, TREND_VALUES.tensSecondWithheld), series('b', 2, TREND_VALUES.counting)],
    });
    expect(shadow.querySelectorAll('svg.plot rect.withheld').length).toBe(1);
    expect(shadow.querySelectorAll('g.series')[0]!.querySelectorAll('rect.column').length).toBe(TREND_DATES.length - 1);
  });

  it('treats an unknown kind as "line"', async () => {
    const { shadow } = await chart({ kind: 'pie', series: [series('a', 1, TREND_VALUES.counting)] });
    expect(shadow.querySelector('path.line')).not.toBeNull();
  });
});

describe('tp-trend-chart value axis', () => {
  it('uses max as the top with 4–5 gridlines, labelled with the unit', async () => {
    const gridlines = 5;
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.tens)], max: 100, unit: '%' });
    expect(texts(shadow.querySelectorAll('.value-labels text'))).toEqual(['0%', '25%', '50%', '75%', '100%']);
    expect(shadow.querySelectorAll('line.gridline').length).toBe(gridlines);
  });

  it('rounds the highest value up to a step without max', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.peakNine)] });
    expect(texts(shadow.querySelectorAll('.value-labels text'))).toEqual(['0', '2.5', '5', '7.5', '10']);
  });

  it('labels days in whole steps with the unit', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.oddDays)], unit: 'days' });
    const labels = texts(shadow.querySelectorAll('.value-labels text'));
    expect(labels).toEqual(['0 days', '2 days', '4 days', '6 days']);
  });

  it('says "1 day" in the singular', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.oneThenGaps)], unit: 'days', max: 4 });
    expect(texts(shadow.querySelectorAll('.value-labels text'))).toEqual([
      '0 days',
      '1 day',
      '2 days',
      '3 days',
      '4 days',
    ]);
    expect(text(shadow.querySelector('path.marker title'))).toBe(`Series a, ${short(TREND_DATES[0]!)}: 1 day`);
  });

  it('places a value at its height on the axis', async () => {
    const { shadow } = await chart({ kind: 'bar', series: [series('a', 1, TREND_VALUES.halves)], max: 100 });
    const gridY = [...shadow.querySelectorAll('line.gridline')].map((line) => Number(line.getAttribute('y1')));
    const column = shadow.querySelector('rect.column')!;
    expect(Number(column.getAttribute('y'))).toBeCloseTo(gridY[2]!, CLOSE_DIGITS);
  });

  it('labels every date when there are few, using the short locale date', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.counting)] });
    expect(texts(shadow.querySelectorAll('.date-labels text'))).toEqual(TREND_DATES.map(short));
  });

  it('labels about one date a week over 30 days, ending on the last', async () => {
    const points = Array.from({ length: LONG_RANGE_DAYS }, (_, i): TrendPoint => {
      const day = new Date(Date.parse(LONG_RANGE_START) + i * MS_PER_DAY).toISOString().slice(0, ISO_DATE_LENGTH);
      return { date: day, value: i };
    });
    const { shadow } = await chart({ series: [{ id: 'a', label: 'A', colorIndex: 1, points }] });
    const labels = texts(shadow.querySelectorAll('.date-labels text'));
    const weekly = 5;
    const week = 7;
    expect(labels.length).toBe(weekly);
    expect(labels[labels.length - 1]).toBe(short(points.at(-1)!.date));
    expect(labels[labels.length - 2]).toBe(short(points.at(-1 - week)!.date));
  });
});

describe('tp-trend-chart withheld points', () => {
  it('draws a withheld point as a hatched band with no marker, and names it in the legend', async () => {
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.tensSecondWithheld), series('b', 2, TREND_VALUES.counting)],
    });
    const bands = shadow.querySelectorAll('svg.plot rect.withheld');
    expect(bands.length).toBe(1);
    const fill = bands[0]!.getAttribute('fill');
    expect(fill).toMatch(/^url\(#.+\)$/);
    const patternId = fill!.slice(URL_PREFIX_LENGTH, -1);
    expect(shadow.querySelector(`pattern#${patternId}`)).not.toBeNull();
    expect(shadow.querySelectorAll('g.series')[0]!.querySelectorAll('path.marker').length).toBe(TREND_DATES.length - 1);
    expect(runs(shadow.querySelector('g.series path.line'))).toBe(2);
    expect(text(shadow.querySelector('.legend .withheld-entry'))).toBe('Not enough contributors');
  });

  it('spans the plot height with the band', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.firstWithheld)], max: 100 });
    const band = shadow.querySelector('svg.plot rect.withheld')!;
    const gridY = [...shadow.querySelectorAll('line.gridline')].map((line) => Number(line.getAttribute('y1')));
    expect(Number(band.getAttribute('y'))).toBeCloseTo(Math.min(...gridY), CLOSE_DIGITS);
    expect(Number(band.getAttribute('y')) + Number(band.getAttribute('height'))).toBeCloseTo(
      Math.max(...gridY),
      CLOSE_DIGITS,
    );
  });

  it('draws one band per date even when several series are withheld there', async () => {
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.firstWithheld), series('b', 2, TREND_VALUES.firstWithheld)],
    });
    expect(shadow.querySelectorAll('svg.plot rect.withheld').length).toBe(1);
  });

  it('takes its own withheld text', async () => {
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.countingSecondWithheld)],
      withheldText: 'Hidden for privacy',
    });
    expect(text(shadow.querySelector('.legend .withheld-entry'))).toBe('Hidden for privacy');
  });

  it('has no withheld legend entry when nothing is withheld', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.countingWithGap)] });
    expect(shadow.querySelector('.legend .withheld-entry')).toBeNull();
    expect(shadow.querySelector('rect.withheld')).toBeNull();
  });
});

describe('tp-trend-chart legend', () => {
  it('lists every series label under the chart, with its colour and shape', async () => {
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.counting, 'Exercise'), series('b', 2, TREND_VALUES.counting, 'Hydration')],
    });
    const figure = shadow.querySelector('figure')!;
    const children = [...figure.children];
    expect(children.indexOf(shadow.querySelector('.legend')!)).toBeGreaterThan(
      children.indexOf(shadow.querySelector('svg.plot')!),
    );
    const items = [...shadow.querySelectorAll('.legend .legend-item')];
    expect(texts(items)).toEqual(['Exercise', 'Hydration']);
    expect(items[0]!.querySelector('svg.swatch')?.classList.contains('series-1')).toBe(true);
    expect(items[0]!.querySelector('svg.swatch path.marker')?.classList.contains('circle')).toBe(true);
    expect(items[1]!.querySelector('svg.swatch path.marker')?.classList.contains('square')).toBe(true);
    for (const swatch of shadow.querySelectorAll('.legend svg.swatch')) {
      expect(swatch.getAttribute('aria-hidden')).toBe('true');
    }
  });

  it('renders labels as text, never as HTML', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.counting, '<img src=x onerror=alert(1)>')] });
    expect(shadow.querySelector('img')).toBeNull();
    expect(text(shadow.querySelector('.legend .label'))).toBe('<img src=x onerror=alert(1)>');
  });
});

describe('tp-trend-chart values table', () => {
  it('hides the table until "Show values" is pressed, and reports it with aria-expanded', async () => {
    const { shadow, waitForChanges } = await chart({ series: [series('a', 1, TREND_VALUES.counting)] });
    const button = shadow.querySelector('button')!;
    const table = () => shadow.querySelector('table')!;
    expect(text(button)).toBe('Show values');
    expect(button.getAttribute('type')).toBe('button');
    expect(button.getAttribute('aria-expanded')).toBe('false');
    expect(button.getAttribute('aria-controls')).toBe(table().id);
    expect(table().hasAttribute('hidden')).toBe(true);

    button.click();
    await waitForChanges();
    expect(button.getAttribute('aria-expanded')).toBe('true');
    expect(table().hasAttribute('hidden')).toBe(false);

    button.click();
    await waitForChanges();
    expect(button.getAttribute('aria-expanded')).toBe('false');
    expect(table().hasAttribute('hidden')).toBe(true);
  });

  it('lists every point: a row per date, a column per series, withheld and missing ones in words', async () => {
    const { shadow } = await chart({
      series: [
        series('a', 1, TREND_VALUES.percentMixed, 'Exercise'),
        series('b', 2, TREND_VALUES.counting, 'Hydration'),
      ],
      unit: '%',
    });
    const headers = [...shadow.querySelectorAll('table thead th')];
    expect(texts(headers)).toEqual(['Date', 'Exercise', 'Hydration']);
    expect(headers.map((th) => th.getAttribute('scope'))).toEqual(['col', 'col', 'col']);
    expect(tableRows(shadow)).toEqual([
      [long(TREND_DATES[0]!), '67%', '1%'],
      [long(TREND_DATES[1]!), 'Not enough contributors', '2%'],
      [long(TREND_DATES[2]!), 'No entries', '3%'],
      [long(TREND_DATES.at(-1)!), '0%', '4%'],
    ]);
    for (const th of shadow.querySelectorAll('table tbody th')) {
      expect(th.getAttribute('scope')).toBe('row');
    }
  });

  it('uses the withheld text and the days unit in the table', async () => {
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.withheldThenGap)],
      unit: 'days',
      withheldText: 'Hidden',
    });
    expect(tableRows(shadow).map((row) => row[1])).toEqual(['1 day', 'Hidden', '4 days', 'No entries']);
  });

  it('captions the table with the chart caption', async () => {
    const { shadow } = await chart({ caption: 'Done per day', series: [series('a', 1, TREND_VALUES.counting)] });
    expect(text(shadow.querySelector('table caption'))).toBe('Done per day');
  });
});

describe('tp-trend-chart states', () => {
  it('shows "Loading chart…" and no plot while loading', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.counting)], state: 'loading' });
    expect(text(shadow.querySelector('.message'))).toBe('Loading chart…');
    expect(shadow.querySelector('svg.plot')).toBeNull();
    expect(shadow.querySelector('button')).toBeNull();
  });

  it('shows the empty text and no axes when empty', async () => {
    const { shadow } = await chart({
      series: [series('a', 1, TREND_VALUES.counting)],
      state: 'empty',
      emptyText: 'Log a habit to see your trend.',
    });
    expect(text(shadow.querySelector('.message'))).toBe('Log a habit to see your trend.');
    expect(shadow.querySelector('svg.plot')).toBeNull();
    expect(shadow.querySelector('.value-labels')).toBeNull();
  });

  it('defaults the empty text to "Nothing to show yet."', async () => {
    const { shadow } = await chart({ state: 'empty' });
    expect(text(shadow.querySelector('.message'))).toBe('Nothing to show yet.');
  });

  it('shows the empty text when ready without any series', async () => {
    const { shadow } = await chart({});
    expect(text(shadow.querySelector('.message'))).toBe('Nothing to show yet.');
    expect(shadow.querySelector('svg.plot')).toBeNull();
  });

  it('shows "Chart temporarily unavailable" in the muted style', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.counting)], state: 'unavailable' });
    const message = shadow.querySelector('.message')!;
    expect(text(message)).toBe('Chart temporarily unavailable');
    expect(message.classList.contains('unavailable')).toBe(true);
    expect(shadow.querySelector('svg.plot')).toBeNull();
  });

  it('keeps the caption visible in every state', async () => {
    for (const state of ['loading', 'empty', 'unavailable']) {
      const { shadow } = await chart({ caption: 'Streaks', state });
      expect(text(shadow.querySelector('figcaption'))).toBe('Streaks');
    }
  });

  it('renders an unknown state as ready', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.counting)], state: 'exploded' });
    expect(shadow.querySelector('svg.plot')).not.toBeNull();
  });
});

describe('tp-trend-chart accessibility', () => {
  it('names the SVG image by the visible caption', async () => {
    const { shadow } = await chart({
      caption: 'Completion rate, last 30 days',
      series: [series('a', 1, TREND_VALUES.counting)],
    });
    const svg = shadow.querySelector('svg.plot')!;
    expect(svg.getAttribute('role')).toBe('img');
    const labelledBy = svg.getAttribute('aria-labelledby')!;
    expect(text(shadow.getElementById(labelledBy))).toBe('Completion rate, last 30 days');
  });
});

describe('tp-trend-chart styling hooks', () => {
  it('exposes the chart, plot, legend, values-toggle and values-table parts', async () => {
    const { shadow } = await chart({ series: [series('a', 1, TREND_VALUES.counting)] });
    expect(shadow.querySelector('figure')?.getAttribute('part')).toBe('chart');
    expect(shadow.querySelector('svg.plot')?.getAttribute('part')).toBe('plot');
    expect(shadow.querySelector('ul.legend')?.getAttribute('part')).toBe('legend');
    expect(shadow.querySelector('button')?.getAttribute('part')).toBe('values-toggle');
    expect(shadow.querySelector('table')?.getAttribute('part')).toBe('values-table');
  });
});
