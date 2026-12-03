# Contract: challenges and badges in the app's routes

New routes, a dashboard section and navigation for challenges (FR-025 to FR-029, research R15).
Slices 3 to 5's web-routes contracts apply to everything not mentioned here. Every route needs a
session, as before.

| Route | Who | Shows | Reads | Writes |
|---|---|---|---|---|
| `/challenges` | everyone | The challenge list with filters: status (upcoming, active, ended; default active and upcoming), activity type, date range. Each row: name, activity type, dates, target, status, last day to join, "Joined" | `listChallenges` | – |
| `/challenges/[challengeId]` | everyone | Details, last day to join, the join button or "You're taking part", own progress (`tp-progress-card`), the leaderboard (`tp-leaderboard`), and "No habit of yours counts toward this yet" with a link to `/habits/new?activityType=…` when the member has no active habit of the type (FR-005 scenario 5) | `getChallenge`, `getMyProgress` (when joined), `getLeaderboard`, Identity's team list, the member's habits | `joinChallenge` |
| `/challenges/badges` | everyone | Every badge (`tp-badge`), earned first in catalog order | `getMyBadges` | – |
| `/admin/challenges` | administrators (inside the existing `/admin` guard) | The create form, and the list of challenges with a delete action | `listChallenges` (all statuses) | `createChallenge`, `deleteChallenge` |
| `/` (dashboard) | everyone | New "Challenges" section: one `tp-progress-card` per active joined challenge (own progress) and the own team's standing line; a link to `/challenges` when there are none | `listChallenges?joined=true&status=active`, then `getMyProgress` and `getLeaderboard` per challenge | – |

**Navigation (`#lib/navigation.ts`):** "Challenges" (`/challenges`) for every role, after
"Habits". The administration page links to "Challenges" (`/admin/challenges`) beside Teams and
Users. Navigation is a convenience only: the service enforces every role check (FR-025).

**Join flow:** the button calls `joinChallenge(id, localToday())`. On `201` or `200` the page shows
"You're taking part" and starts `watchProgress`. On `409` it shows the problem's detail ("The
target can no longer be reached in the days left.") and hides the button. On `404` it shows the
not-found page.

**Delete flow (admin):** a confirmation, then `deleteChallenge`. `204` removes the row. `409` shows
"People have joined this challenge, so it can't be deleted." in the row.

**Leaderboard team names:** `allTeams()` (`#lib/teams.ts`, slice 3) maps `teamId` to a name. An
unknown `teamId` shows "Unknown team". The viewer's own team comes from the session's `team_id`.

## API client (`#lib/api/client.ts`)

```ts
challengeApi.list(query: { today: string; status?: ChallengeStatus[]; activityType?: ActivityType;
                           from?: string; to?: string; joined?: boolean; page?: number; pageSize?: number }): Promise<ChallengePage>
challengeApi.create(body: CreateChallengeRequest, today: string): Promise<Challenge>
challengeApi.get(challengeId: string, today: string): Promise<Challenge>
challengeApi.remove(challengeId: string): Promise<void>
challengeApi.join(challengeId: string, today: string): Promise<{ enrollment: Enrollment; created: boolean }>
challengeApi.getProgress(challengeId: string): Promise<Progress>
challengeApi.getLeaderboard(challengeId: string, today: string): Promise<Leaderboard>
challengeApi.getBadges(): Promise<BadgeCollection>
```

The types are generated from `contracts/openapi/challenge.yaml`: the app's `generate` script adds
it, writing `src/lib/api/generated/challenge.d.ts` (git-ignored).

## Helpers

`#lib/url-filters.ts` (extended):

```ts
CHALLENGE_STATUSES: readonly ChallengeStatus[]            // ['upcoming', 'active', 'ended']
DEFAULT_CHALLENGE_STATUSES: readonly ChallengeStatus[]    // ['active', 'upcoming']
readChallengeFilters(params: QueryParams): ChallengeFilters
writeChallengeFilters(filters: ChallengeFilters): URLSearchParams
```

`#lib/challenges.ts` (new):

```ts
watchProgress(challengeId: string, previous: Progress,
              options?: { intervalMs?: number; timeoutMs?: number; signal?: AbortSignal }): Promise<Progress>
leaderboardRows(leaderboard: Leaderboard, teams: TeamRef[]): LeaderboardRow[]
```

`watchProgress` re-reads every `intervalMs` (1000) until the values differ from `previous` or
`timeoutMs` (10000) passes, like slice 5's `watchStreak`.

## States on each page

| Area | `loading` | `unavailable` (503 or network) | Empty |
|---|---|---|---|
| Challenge list | "Loading challenges…" | The page's error message with a retry button (the list is the page) | "No challenges match these filters." |
| Own progress | Card in `loading` | Card in `unavailable`; the join button and leaderboard still work | Not joined: no card |
| Leaderboard | `tp-leaderboard` `loading` | `tp-leaderboard` `unavailable`; the rest of the page works | "No team has joined yet. Be the first." |
| Badges | "Loading badges…" | "Badges temporarily unavailable" | Never empty: the catalog always shows |
| Dashboard section | Cards in `loading` | Cards in `unavailable`; habits and streaks unaffected | "You haven't joined a challenge yet" and a link |

**After logging on the dashboard:** when the logged habit's activity type matches an active joined
challenge, that challenge's card runs `watchProgress` and re-reads the leaderboard once when the
value changes (FR-027).
