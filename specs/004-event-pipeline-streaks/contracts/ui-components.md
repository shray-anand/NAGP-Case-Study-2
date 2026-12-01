# Contract: library components for streaks

Changes to the Stencil library (`frontend/ui-components`), which the app consumes as custom
elements (FR-023, FR-026, research R13). Slice 4's
[ui-components.md](../../003-habits-activity-logging/contracts/ui-components.md) still applies to
everything not mentioned here.

## `tp-streak` (new)

| Prop | Type | Default | Meaning |
|---|---|---|---|
| `current` | `number` | `0` | Current streak in days. Negative or non-integer values render as 0 |
| `longest` | `number` | `0` | Longest streak in days. Rendered as `max(longest, current)` |
| `state` | `'ready' \| 'loading' \| 'unavailable'` | `'ready'` | What to show |

**Rendering:**

| State | Text | Notes |
|---|---|---|
| `ready`, `longest` 0 | "No streak yet" | Muted colour |
| `ready`, `current` > 0 | "{current}-day streak" and "Best: {longest} days" | "1-day streak", "Best: 1 day" for 1 |
| `ready`, `current` 0, `longest` > 0 | "No current streak" and "Best: {longest} days" | |
| `loading` | "Checking streak…" | No spinner animation when `prefers-reduced-motion` is set |
| `unavailable` | "Streak temporarily unavailable" | Muted colour. Not an error colour: the rest of the card works |

**Accessibility:**
- The text sits in a `<span role="status" aria-live="polite">`, so an update after logging is
  announced once.
- Colour is never the only signal: every state has its own text.

**Parts:** `streak`, `best`.

**Tokens** (defined in `src/tokens/tokens.css`. The library has no dark theme yet, so there are light values only; a dark theme must add both):
- `--tp-color-streak-active`: the current streak's text. It must reach a 4.5:1 contrast ratio
  against `--tp-color-surface`, which `contrast.test.ts` checks.
- `--tp-color-streak-muted`: the "no streak" and "unavailable" text. Also 4.5:1.

## `tp-habit-card` (changed)

- A new named slot, **`streak`**, rendered between the meta line and the description. When the
  slot is empty, it collapses to no height.
- Nothing else changes.

## Preview

`src/index.html` gains `tp-streak` in all three states and a card with the slot filled.
