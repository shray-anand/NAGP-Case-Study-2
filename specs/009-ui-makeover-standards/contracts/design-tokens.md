# Design tokens

Defined once in `frontend/ui-components/src/tokens/tokens.css` (FR-001). Existing names are kept so
the eight existing components keep working; values change. New names are marked **new**. The values
are the plan's; `contrast.test.ts` is the gate and may move a value, never remove a pair (FR-016).

## Colour

| Token | Value | Role |
| --- | --- | --- |
| `--tp-color-surface` | `#EEF3F6` Glacier | background: the one page ground |
| `--tp-color-surface-raised` | `#FFFFFF` | background: dialogs, inputs, menus only |
| `--tp-color-text` | `#1E2A4A` Ink | text |
| `--tp-color-text-muted` | `#4B5671` | text |
| `--tp-color-primary` | `#1F5E4E` Pine | graphic and text: actions, links, done marks |
| `--tp-color-on-primary` | `#FFFFFF` | text on primary |
| `--tp-color-success` | `#1F5E4E` | graphic (alias of primary) |
| `--tp-color-danger` | `#7A2E4F` Plum | text and graphic: errors, missed marks |
| `--tp-color-border` | `#C9D3DC` | decorative only |
| `--tp-color-focus` **new** | `#1F5E4E` | focus ring, 2 px plus 2 px offset |
| `--tp-color-streak-band` **new** | `#E8A33D` Marigold | decorative: the band behind done runs |
| `--tp-color-streak-band-edge` **new** | `#B06F0A` | graphic: the band's outline |
| `--tp-color-streak-active` | `#8A5300` | text: streak counts |
| `--tp-color-streak-muted` | `#4B5671` | text |
| `--tp-color-badge-earned` | `#1F5E4E` | text |
| `--tp-color-badge-locked` | `#4B5671` | text |
| `--tp-color-leaderboard-own-team` | `#DCEBE5` | background under text and muted text |
| `--tp-color-status-done` / `-text` | `#DCEBE5` / `#174A3D` | status |
| `--tp-color-status-missed` / `-text` | `#F3E3EA` / `#7A2E4F` | status |
| `--tp-color-status-unlogged` / `-text` | `#E3E9EE` / `#3F4A5E` | status |
| `--tp-color-status-active` / `-text` | `#E0E8F5` / `#1F3F80` | status |
| `--tp-color-status-completed` / `-text` | `#ECE6F7` / `#4B2A91` | status |
| `--tp-color-status-archived` / `-text` | `#E6E8EB` / `#474B52` | status |
| `--tp-color-trend-1` to `-5` | `#D56F2C`, `#2856DC`, `#4498A0`, `#AE047C`, `#495B0D` | graphic; only `-3` changes (R9) |
| `--tp-color-trend-grid`, `-axis-text`, `-withheld` | `#D9E1E8`, `#4B5671`, `#6B7480` | decorative, text, graphic |

## Type

| Token | Value |
| --- | --- |
| `--tp-font-family-base` | `'Schibsted Grotesk', 'Schibsted Grotesk Fallback', system-ui, sans-serif` |
| `--tp-font-size-sm` / `-md` / `-lg` / `-xl` | `0.875rem` / `1rem` / `1.125rem` / `1.5rem` |
| `--tp-font-size-lead` **new** / `-display` **new** | `1.3125rem` / `2.25rem` |
| `--tp-font-weight-regular` / `-medium` **new** / `-bold` | `400` / `560` / `700` |
| `--tp-font-line-height-base` / `-tight` **new** | `1.5` / `1.2` |
| `--tp-measure` **new** | `68ch` |

## Space, size, radius, elevation, motion

| Token | Value |
| --- | --- |
| `--tp-space-1` … `-8` | unchanged 4 px steps; **new** `-10` `40px`, `-12` `48px`, `-16` `64px` |
| `--tp-size-ring-*` | unchanged |
| `--tp-size-ribbon-day` **new** / `-ribbon-mark` **new** | `44px` (touch target) / `20px` |
| `--tp-size-page-max` **new** / `-nav-collapse` **new** | `72rem` / `40rem` (for reference; media queries repeat the literal, R7 exempts `@media`) |
| `--tp-size-focus-ring` **new** / `-hairline` **new** | `2px` / `1px` (focus outline and offset; borders and dividers) |
| `--tp-size-trend-line` **new** / `-trend-marker-outline` **new** | `2px` / `1.5px` (tp-trend-chart's series lines; the surface ring around its markers) |
| `--tp-radius-sm` / `-md` / `-full` | `2px` / `6px` / `9999px` |
| `--tp-elevation-1` / `-2` | dialog and menu only; Ink-tinted |
| `--tp-motion-duration-short` / `-medium` **new** | `120ms` / `200ms`; both `0ms` under `prefers-reduced-motion: reduce` |
| `--tp-motion-easing` **new** | `cubic-bezier(0.2, 0, 0, 1)` |
| `--tp-z-dialog` **new** / `-menu` **new** | `100` / `50` |

## Contrast pairs checked

Every text token on `surface` and `surface-raised` at 4.5:1; every graphic token and the focus ring
at 3:1; each status text on its background at 4.5:1; `on-primary` on `primary`; text and muted on
`leaderboard-own-team`; `streak-band-edge` on `surface` at 3:1. The trend colours keep a colour-vision
separation check: every pair at least 22 apart in OKLab (×100) with full colour vision and 12 under
simulated protanopia and deuteranopia (R9). `streak-band` and `border` are decorative and exempt.
