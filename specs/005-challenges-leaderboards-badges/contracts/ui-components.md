# Contract: library components for challenges and badges

New components in the Stencil library (`frontend/ui-components`), which the app consumes as custom
elements (FR-028, research R15). The constitution names leaderboard tables, progress rings and
progress cards as library components. Slices 4 and 5's component contracts still apply to
everything not mentioned here. `tp-progress-ring` (`value`, `label`, `size`) is reused unchanged.

The library has no dark theme yet, so tokens have light values only, as in slice 5. A dark theme
must add both.

## `tp-leaderboard` (new)

A semantic table of team standings. It renders what it's given and never ranks or suppresses
anything itself: the service does that (FR-016).

| Prop | Type | Default | Meaning |
|---|---|---|---|
| `rows` | `LeaderboardRow[]` | `[]` | In display order. `LeaderboardRow` = `{ teamId, teamName, ranked, rank, percentComplete, score, participants }`, the service's `TeamStanding` plus a name |
| `ownTeamId` | `string \| undefined` | – | The viewer's team, highlighted and marked "Your team" |
| `results` | `'notStarted' \| 'live' \| 'provisional' \| 'final'` | `'live'` | The caption's status line |
| `finalOn` | `string \| undefined` | – | `YYYY-MM-DD`, shown with `provisional` |
| `state` | `'ready' \| 'loading' \| 'unavailable'` | `'ready'` | What to show |
| `caption` | `string` | `'Team standings'` | The table caption |

**Rendering:**

| Case | Output |
|---|---|
| Ranked row | Rank, team name, "{percentComplete}%", "{score} days", "{participants} participants" |
| Unranked row | No rank; team name; one cell spanning the figures: "Not enough participants yet" |
| `rows` empty, `ready` | "No team has joined yet. Be the first." |
| `results: notStarted` | Caption line "Starts soon" |
| `results: provisional` | Caption line "Provisional until {finalOn}: late days can still be logged" |
| `results: final` | Caption line "Final results" |
| `loading` | "Loading standings…" |
| `unavailable` | "Standings temporarily unavailable" (muted, not an error colour) |

**Accessibility:** a real `<table>` with `<caption>` and `<th scope="col">`. The own-team row has
`aria-current="true"` plus the visible text "Your team"; colour is never the only signal. Ties are
announced by the repeated rank number.

**Parts:** `table`, `row`, `own-team`, `unranked`.

**Tokens:** `--tp-color-leaderboard-own-team` (the own-team row's background). Text on it must
reach 4.5:1, checked by `contrast.test.ts`.

## `tp-progress-card` (new)

A card with a heading, a `tp-progress-ring` and two lines of text. Used for the member's own
progress and for their team's standing.

| Prop | Type | Default | Meaning |
|---|---|---|---|
| `heading` | `string` | – | For example the challenge name, or "Your team" |
| `value` | `number` | `0` | 0–100, passed to the ring. Out-of-range values are clamped |
| `valueText` | `string` | `''` | The main line, for example "4 of 15 days" |
| `detail` | `string` | `''` | The secondary line, for example "Rank 2 of 5" or "Not enough participants yet" |
| `state` | `'ready' \| 'loading' \| 'unavailable'` | `'ready'` | `loading` shows "Loading…" and an empty ring; `unavailable` shows "Temporarily unavailable" |
| `href` | `string \| undefined` | – | When set, the heading is a link |

**Accessibility:** the value line sits in a `role="status" aria-live="polite"` region, so an
update after logging is announced once. The ring's `label` is the heading plus the value text.

**Parts:** `card`, `heading`, `value`, `detail`.

## `tp-badge` (new)

| Prop | Type | Default | Meaning |
|---|---|---|---|
| `name` | `string` | – | The badge name |
| `description` | `string` | – | What it asks for |
| `earnedOn` | `string \| undefined` | – | `YYYY-MM-DD` when earned. Absent: not earned yet |

**Rendering:** earned → the name, "Earned {date}" (formatted with the browser's locale) and the
description. Not earned → the name, "Not earned yet" and the description, in the locked colours.

**Accessibility:** an `<article>` with the name as its heading. Earned and not-earned states differ
in text, not just colour.

**Parts:** `badge`, `name`, `status`, `description`.

**Tokens:** `--tp-color-badge-earned` (accent and status text) and `--tp-color-badge-locked`
(locked text). Both must reach 4.5:1 against `--tp-color-surface`.

## Preview

`src/index.html` gains a leaderboard with ranked, tied, unranked and own-team rows and each state, a
progress card in each state, and an earned and a locked badge.
