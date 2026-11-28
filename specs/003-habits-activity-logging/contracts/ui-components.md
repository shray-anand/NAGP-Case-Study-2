# UI components added by this slice

Additions to [the library contract](../../001-platform-foundation/contracts/ui-components.md).
The exports, the build and the registration through `defineCustomElements()` are unchanged. The
components use only the design tokens, never literal colours or sizes (FR-032, research R14).

## `<tp-status-badge>`

| Property (attribute) | Type | Default | Rule |
|---|---|---|---|
| `status` (`status`) | `done` \| `missed` \| `unlogged` \| `active` \| `completed` \| `archived` | **required** | An unknown value renders as `unlogged` |
| `label` (`label`) | string | the status in words: "Done", "Missed", "Not logged", "Active", "Completed", "Archived" | Overrides the visible text, for example "Done today" |

- **Rendering:** a pill with text, always. Colour comes from `--tp-color-status-<status>` and
  `--tp-color-status-<status>-text`. Colour is never the only signal.
- **Accessibility:** the text is the accessible name. There's no `role`, because it is static
  text.
- **Shadow DOM:** yes. Part `badge` for app-level overrides.

## `<tp-habit-card>`

| Property (attribute) | Type | Default | Rule |
|---|---|---|---|
| `heading` (`heading`) | string | **required** | The habit name. Rendered as text, never as HTML |
| `activity-type` (`activity-type`) | string | **required** | Shown as a label. The app passes its own display label |
| `visibility` (`visibility`) | `private` \| `team-shared` | `private` | Shown as "Private" or "Shared with team" |
| `status` (`status`) | `active` \| `completed` \| `archived` | `active` | Rendered through `tp-status-badge` |
| `href` (`href`) | string | none | When set, the heading is a link to it |

- **Slots:**
  - the default slot for actions, such as the dashboard's Done and Missed buttons
  - `description` for the habit's description
- **Shadow DOM:** yes. Parts `card`, `heading` and `meta`.

## Tokens added to `tokens.css`

| Token | Use |
|---|---|
| `--tp-color-status-done`, `--tp-color-status-done-text` | Done |
| `--tp-color-status-missed`, `--tp-color-status-missed-text` | Missed |
| `--tp-color-status-unlogged`, `--tp-color-status-unlogged-text` | Not logged |
| `--tp-color-status-active`, `--tp-color-status-active-text` | Active habit |
| `--tp-color-status-completed`, `--tp-color-status-completed-text` | Completed habit |
| `--tp-color-status-archived`, `--tp-color-status-archived-text` | Archived habit |

Each `-text` token meets WCAG AA (4.5:1) on its background token. The library's existing contrast
test is extended to cover every pair.

## Preview

Both components get an entry in the library's preview page (`npm run start -w
@teampulse/ui-components`), showing every status.
