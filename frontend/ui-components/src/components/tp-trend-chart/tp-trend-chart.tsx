// tp-trend-chart (FR-013, specs/006 contracts/ui-components.md, research R14): one to five series
// over the same dates as a line chart or grouped columns, with a legend and a "Show values" table.
// It never computes, suppresses or fills anything; series differ by colour and by marker shape.
import { Component, Host, Prop, State, h, type VNode } from '@stencil/core';
import { CAPTION_ID, CHART_STATES, KINDS, TABLE_ID, UNITS } from './constants';
import { Legend } from './legend';
import { trendChartMessages as m } from './messages';
import { Plot } from './plot';
import { drawnSeries, hasValue, withUnit } from './scales';
import type { TrendChartKind, TrendChartState, TrendPoint, TrendSeries, TrendUnit } from './types';
import { ValuesTable } from './values-table';

/** A trend over dates. */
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
  @Prop() emptyText: string = m.empty;

  /** The legend entry and table text for withheld points. */
  @Prop() withheldText: string = m.withheld;

  /** Whether the values table is shown. */
  @State() valuesShown = false;

  /** Renders the caption, then the state's message or the plot, legend, toggle and table. */
  render(): VNode {
    const kind = KINDS.includes(this.kind) ? this.kind : 'line';
    const unit = UNITS.includes(this.unit) ? this.unit : '';
    const series = drawnSeries(this.series);
    const dates = (series[0]?.points ?? []).map((point) => point.date);
    const state = this.shownState(dates.length);
    const message = this.message(state);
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
              <Plot series={series} dates={dates} kind={kind} unit={unit} max={this.max} />,
              <Legend series={series} kind={kind} withheldText={anyWithheld ? this.withheldText : null} />,
              <button
                type="button"
                part="values-toggle"
                class="values-toggle"
                aria-expanded={this.valuesShown ? 'true' : 'false'}
                aria-controls={TABLE_ID}
                onClick={() => (this.valuesShown = !this.valuesShown)}
              >
                {m.showValues}
              </button>,
              <ValuesTable
                series={series}
                dates={dates}
                caption={this.caption}
                hidden={!this.valuesShown}
                cellText={(point) => this.cellText(point, unit)}
              />,
            ]
          )}
        </figure>
      </Host>
    );
  }

  /** The state to show: a ready chart with no dates is empty. */
  private shownState(dateCount: number): TrendChartState {
    const state = CHART_STATES.includes(this.state) ? this.state : 'ready';
    return state === 'ready' && dateCount === 0 ? 'empty' : state;
  }

  /** The text shown in place of the chart, or null when the chart shows. */
  private message(state: TrendChartState): string | null {
    switch (state) {
      case 'loading':
        return m.loading;
      case 'unavailable':
        return m.unavailable;
      case 'empty':
        return this.emptyText;
      default:
        return null;
    }
  }

  /** A point's value as text: the figure with its unit, the withheld text, or "No entries". */
  private cellText(point: TrendPoint | undefined, unit: TrendUnit): string {
    if (point?.withheld === true) {
      return this.withheldText;
    }
    return hasValue(point) ? withUnit(point.value, unit) : m.noEntries;
  }
}
