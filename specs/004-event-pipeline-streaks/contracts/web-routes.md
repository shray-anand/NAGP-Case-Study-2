# Contract: streaks in the app's routes

No new route. Three existing routes show streaks (FR-023 to FR-025, research R13). Slice 4's
[web-routes.md](../../003-habits-activity-logging/contracts/web-routes.md) applies to everything
not mentioned here.

| Route | Streak display | Reads | Refresh after a log |
|---|---|---|---|
| `/` (dashboard, Today) | `tp-streak` in each active habit card's `streak` slot | `loadStreaks(localToday())` once, in parallel with the habits and today's entries | Yes: `watchStreak` for the logged habit |
| `/habits` | `tp-streak` in each card's slot, every status | `loadStreaks(localToday())` once per visit, not per filter change | No logging controls on this page |
| `/habits/[habitId]` | `tp-streak` near the habit's heading | `getStreak(habitId, localToday())` | Yes, after logging a day from this page |
| `/habits/team` | None. Teammates' streaks are never shown | None | n/a |
| `/habits/history` | None | None | n/a |

## API client (`#lib/api/client.ts`)

```ts
trackingApi.getStreak(habitId: string, today: string): Promise<Streak>
trackingApi.listStreaks(query: { today: string; page?: number; pageSize?: number }): Promise<StreakPage>
```

The types are generated from `contracts/openapi/tracking.yaml`.

## Helpers (`#lib/streaks.ts`)

```ts
loadStreaks(today: string): Promise<Map<string, Streak>>   // every page, pageSize 100
watchStreak(habitId: string, previous: Streak, today: string,
            options?: { intervalMs?: number; timeoutMs?: number; signal?: AbortSignal }): Promise<Streak>
```

- `watchStreak` re-reads every `intervalMs` (default 1000). It resolves with the first reading
  whose `currentStreak` or `longestStreak` differs from `previous`. Otherwise it resolves with
  the last reading after `timeoutMs` (default 10000).
- When `signal` aborts, it stops at once and resolves with `previous`.
- A failed reading during a watch is skipped. The watch goes on, and the shown value stays.

## States on each page

- **Before the first read:** `state="loading"`.
- **The read fails** (`503`, network, or timeout through `ApiProblem.isUnavailable`):
  `state="unavailable"` on every streak on that page. Habits, today's controls and the progress
  ring render and work as before (FR-025).
- **No item for a habit:** `current=0` and `longest=0`, so `tp-streak` shows "No streak yet".
