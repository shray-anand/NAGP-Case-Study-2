# UI components

## Fixed on the existing eight (FR-013)

`tp-badge`, `tp-habit-card`, `tp-leaderboard`, `tp-progress-card`, `tp-progress-ring`,
`tp-status-badge`, `tp-streak` and `tp-trend-chart` keep their tag, `shadow: true`, every property
(name, type, default), event and slot, as listed in `src/svelte-elements.d.ts` today. Only styles,
internal file layout (R7 limits split `tp-trend-chart`) and built-in strings (moved to
`messages.ts`, same defaults) change. Every existing spec test keeps passing unchanged except for
markup-only selectors.

`tp-habit-card`'s default slot, which held `DayLogControls`, now takes `tp-week-ribbon`.

## New components (FR-014)

All are `scoped: true` (R2). Every string property defaults from the component's `messages.ts`
(R4). Properties are listed as `attribute` (property when it differs): type = default.

### `tp-week-ribbon`

Seven days of one habit; logs the selected day through events (R3). A day whose `selectable` is
false is an `aria-disabled` item in the arrow-key group: reachable and announced with
`unavailable-label`, but it can't be selected and opens no action row.

| Property | Type | Notes |
| --- | --- | --- |
| `days` (property only) | `RibbonDay[]` | exactly 7, oldest first, today last (data-model.md) |
| `selected-day` | `string \| null` = today | `YYYY-MM-DD` |
| `pending-day` | `string \| null` = `null` | disables the action row |
| `message` | `string \| null` = `null` | shown in a `role="alert"` region |
| `can-retry` | `boolean` = `false` | shows the retry button |
| `read-only` | `boolean` = `false` | archived habit: no action row; every day stays reachable and announced but cannot be logged |
| `label` | `string` | group name, for example "Drink water" |
| `done-label`, `missed-label`, `retry-label`, `today-label`, `unavailable-label` | `string` | defaults "Done", "Missed", "Retry", "Today", "Not available" |
| `status-labels` (property only) | `Record<status, string>` | each status's words in a day's announcement: "done", "missed", "not logged" |

Selecting a day sets `selected-day` and emits `tpSelectDay`. Arrow keys move focus and select the
day they reach when it is available; Enter and Space select the focused day. Each day is a `radio`
named "<weekday> <day> <month>, <status>", with ", Today" and ", Not available" added when they
apply; the action row is a `group` named "<label>, <Today or the day>".

| Event | Detail |
| --- | --- |
| `tpLog` | `{ day: string; status: 'done' \| 'missed' }` |
| `tpRetry` | none |
| `tpSelectDay` | `{ day: string }` |

### `tp-page-header`

| Property | Type |
| --- | --- |
| `heading` | `string`, rendered as the page's `h1` |
| `lead` | `string \| null`, one sentence under it |

Slot `actions`: page-level buttons or links.

### `tp-section`

One independently loaded area (FR-024).

| Property | Type |
| --- | --- |
| `heading` | `string`, rendered as `h2` (`level` 2 or 3) |
| `state` | `'loading' \| 'unavailable' \| 'empty' \| 'ready'` |
| `loading-text`, `unavailable-text` | `string` |
| `can-retry`, `retry-label` | `boolean`, `string` |

Slots: default (shown when `ready`), `empty` (shown when `empty`), `actions` (beside the heading).
Sets `aria-busy` while loading; the unavailable text is a `role="status"` region. Event `tpRetry`.

### `tp-empty-state`

`message` (`string`) and the slot `action` (one link or button naming the next step, FR-007).

### `tp-confirm-dialog`

A native `<dialog>` opened with `showModal()`.

| Property | Type |
| --- | --- |
| `open` | `boolean` |
| `heading`, `message` | `string` |
| `confirm-label`, `cancel-label` | `string` (defaults "Confirm", "Cancel") |
| `tone` | `'default' \| 'danger'` |

Events `tpConfirm`, `tpCancel` (Escape and backdrop click cancel). Focus returns to the opener.

### `tp-button`

Styles one slotted native `<button>` or `<a>` (R2), so form submission, `type`, `disabled` and the
accessible name stay the app's. `variant`: `'primary' | 'secondary' | 'quiet' | 'danger'`. `size`:
`'md' | 'sm'`.

### `tp-form-field`

Lays out one slotted native control with its label, hint and error, all rendered in light DOM.

| Property | Type |
| --- | --- |
| `label` | `string`, rendered as `<label for={controlId}>` |
| `control-id` | `string`, the slotted control's `id` |
| `hint`, `error` | `string \| null`; sets the control's `aria-describedby` and `aria-invalid` |
| `required` | `boolean`, adds the visible "required" text |
| `required-text` | `string` = "required" |

The hint's id is `{controlId}-hint` and the error's `{controlId}-error` (FR-036 of slice 3).

### `tp-form-layout`

Stacks fields and puts its `actions` slot last. It also holds the form's error summary, which
replaces the app's `ErrorSummary` (FR-036 of slice 3): a `role="alert"` region at the top with the
form-level message and one link per field error to `#{field}`, shown only when there is something
to report.

| Property | Type |
| --- | --- |
| `columns` | `1 \| 2` = 1 (2 collapses to 1 below 40rem) |
| `message` | `string \| null` = `null`, the form-level message |
| `errors` (property only) | `FormError[]` = `[]`, `{ field, label, messages }`; a field with no messages is left out |
| `summary-title` | `string` = "Check the following:" |

## Preview and tests

Each new component gets an entry in `src/index.html` showing every state, and a spec file covering
each property, event, keyboard path and the reduced-motion case.
