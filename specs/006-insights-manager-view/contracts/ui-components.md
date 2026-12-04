# Contract: `tp-trend-chart`

A new component in the Stencil library (`frontend/ui-components`), which the app consumes as a
custom element (FR-027, research R14). The constitution names trend charts as library components.
Earlier slices' component contracts apply to everything not mentioned here.

The library has no dark theme yet, so tokens have light values only, as in slices 5 and 6. A dark
theme must add both.

## `tp-trend-chart` (new)

One to five series over the same dates, as a line chart (or columns). It draws what it's given and
never computes, suppresses or fills anything itself: the service does that (FR-026, FR-028).

| Prop | Type | Default | Meaning |
|---|---|---|---|
| `caption` | `string` | – | The chart's accessible name and visible title, for example "Completion rate, last 30 days" |
| `series` | `TrendSeries[]` | `[]` | `TrendSeries` = `{ id, label, colorIndex, points }`. `colorIndex` 1–5 picks `--tp-color-trend-<n>`. `points` = `{ date, value, withheld? }[]`, same dates in every series, in date order. `value` is a number or `null` (no entries); `withheld: true` means hidden to protect individuals, with `value` `null` |
| `kind` | `'line' \| 'bar'` | `'line'` | Lines with point markers, or grouped columns |
| `max` | `number \| undefined` | – | The top of the value axis. Absent: the highest value rounded up to a step. Percentages pass `100` |
| `unit` | `'%' \| 'days' \| ''` | `''` | Appended to axis labels and table values ("67%", "4 days") |
| `state` | `'ready' \| 'loading' \| 'empty' \| 'unavailable'` | `'ready'` | What to show |
| `emptyText` | `string` | `'Nothing to show yet.'` | The `empty` state's text |
| `withheldText` | `string` | `'Not enough contributors'` | The legend entry and table text for withheld points |

**Rendering:**

| Case | Output |
|---|---|
| A `null` value | A gap: the line breaks, no marker, no column |
| A withheld point | A hatched band across the plot's height at that date, no value, and one legend entry "{withheldText}" when any point is withheld |
| Axes | Dates along the bottom (about one label a week, the browser's locale, short month and day); values on the left with 4–5 gridlines |
| Several series | One colour and one marker shape per series (circle, square, triangle, diamond, cross), in `colorIndex` order; a legend under the chart |
| `empty` | `emptyText`, no axes |
| `loading` | "Loading chart…" |
| `unavailable` | "Chart temporarily unavailable" (muted, not an error colour) |

**Accessibility:**
- The SVG has `role="img"` and `aria-labelledby` pointing at the caption. Markers have `<title>`s
  ("12 Mar: 67%").
- A "Show values" button (`aria-expanded`) reveals a real `<table>`: a `<caption>`, one row per
  date, one column per series, `<th scope="col">` and `<th scope="row">`. Withheld cells read
  "{withheldText}", `null` cells "No entries". This is FR-027's text alternative.
- Colour is never the only signal: marker shapes and the legend's labels tell series apart, and the
  withheld band has a pattern as well as a colour.

**Parts:** `chart`, `plot`, `legend`, `values-toggle`, `values-table`.

**Tokens** (new, in `src/tokens/tokens.css`, used by the component and available to the app):

| Token | Use | Contrast rule (`contrast.test.ts`) |
|---|---|---|
| `--tp-color-trend-1` … `--tp-color-trend-5` | Series lines, markers and columns. The app maps them to activity types in the canonical order (exercise, hydration, sleep, mindfulness, nutrition), so a type has one colour everywhere | ≥ 3:1 against `--tp-color-surface` (WCAG 1.4.11) |
| `--tp-color-trend-grid` | Gridlines | Decorative; lighter than every series colour |
| `--tp-color-trend-axis-text` | Axis labels | ≥ 4.5:1 against `--tp-color-surface` |
| `--tp-color-trend-withheld` | The withheld band's hatching | ≥ 3:1 against `--tp-color-surface` |

The values are chosen in the implementation task as one palette that passes these checks and stays
distinguishable for the common colour-vision deficiencies.

## Preview

`src/index.html` gains a chart with five series, one with gaps and withheld points, a `bar` chart in
percent, and each state.
