// tp-trend-chart's text (R4): the same English as before slice 10. `emptyText` and `withheldText`
// default from here.

/** English text. */
export const trendChartMessages = Object.freeze({
  empty: 'Nothing to show yet.',
  withheld: 'Not enough contributors',
  noEntries: 'No entries',
  loading: 'Loading chart…',
  unavailable: 'Chart temporarily unavailable',
  showValues: 'Show values',
  date: 'Date',
  /** "67%". */
  percent: (value: string): string => `${value}%`,
  /** "1 day", "4 days". */
  days: (value: number, formatted: string): string => (value === 1 ? '1 day' : `${formatted} days`),
  /** A marker's title: "Hydration, 3 Dec: 67%". */
  markerTitle: (label: string, date: string, value: string): string => `${label}, ${date}: ${value}`,
});
