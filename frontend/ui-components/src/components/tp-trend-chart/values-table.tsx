// tp-trend-chart's "Show values" table (specs/006 FR-027): every figure as text, one row per date,
// one column per series, withheld points and dates without entries written out.
import { h, type FunctionalComponent } from '@stencil/core';
import { formatDate } from '../../utils/dates';
import { TABLE_ID } from './constants';
import { trendChartMessages as m } from './messages';
import { hasValue } from './scales';
import type { ValuesTableProps } from './types';

/** The values table, hidden until the member asks for it. */
export const ValuesTable: FunctionalComponent<ValuesTableProps> = ({ series, dates, caption, hidden, cellText }) => (
  <table part="values-table" class="values" id={TABLE_ID} hidden={hidden}>
    <caption>{caption}</caption>
    <thead>
      <tr>
        <th scope="col">{m.date}</th>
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
            return <td class={kind}>{cellText(point)}</td>;
          })}
        </tr>
      ))}
    </tbody>
  </table>
);
