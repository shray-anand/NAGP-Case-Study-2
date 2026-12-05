# Contract: analytics in the app's routes

New routes and navigation for analytics (FR-023 to FR-029, research R13). Slices 3 to 6's
web-routes contracts apply to everything not mentioned here. Every route needs a session, as before.

| Route | Who | Shows | Reads |
|---|---|---|---|
| `/analytics` | everyone | The filters; "You": a summary line (done, missed, completion rate, habits completed), a completion-rate chart (all types together, or the filtered type), a chart of done days per type, and a streak chart per type with "Longest run in this period" and "Best streak"; then "Your team": the team's completion-rate chart and summary, with withheld figures as gaps | `getMyAnalytics`; `getTeamAnalytics` for the session's `teamId` |
| `/manager` ("Team view") | managers and administrators | The filters; for administrators also a team picker; the team's summary (contributors, done, missed, completion rate), a completion-rate chart over all types together and per type, and a done-count chart per type | `getTeamAnalytics`; Identity's team list (names, and the picker) |

**Guard:** `/manager` has its own `+layout.ts`: a session whose role is neither `manager` nor
`admin` is sent to `/analytics`, as the admin guard sends non-administrators to `/`. A convenience
only: the service refuses every team a caller may not read (FR-024).

**Which team:** managers see `session.managedTeamId`. Administrators see the `team` URL parameter.
Without one, the page asks them to choose a team, and the picker lists `allTeams()` by name.

**Navigation (`#lib/navigation.ts`):** "Analytics" (`/analytics`) for every role, after
"Challenges". "Team view" (`/manager`) for managers and administrators, after "Analytics".

**Filters:** activity type (all, or one of the five) and range: "Last 7 days", "Last 30 days"
(default), "Last 90 days" or "Custom" with two date inputs (`max` = today, `min` = today − 365,
at most 90 days apart; the app never sends a range the service would refuse). They are mirrored
into the URL as `activityType`, `range`, `from` and `to` (and `team` on `/manager`), with `goto(…,
{ replace: true, reset: false })` (SvelteKit 3's way of keeping focus and scroll). Each change re-reads after a 250 ms debounce,
and an older response arriving late is dropped.

**Withheld data (FR-026):** whenever a displayed team figure is withheld, the section shows: "Figures
from fewer than 3 people are hidden to protect individuals. Totals include only the figures shown."
A summary that is itself withheld reads "Not enough contributors in this period".

## API client (`#lib/api/client.ts`)

```ts
insightApi.getMine(query: { today: string; from: string; to: string; activityType?: ActivityType }): Promise<MemberAnalytics>
insightApi.getTeam(teamId: string, query: { today: string; from: string; to: string; activityType?: ActivityType }): Promise<TeamAnalytics>
```

The types are generated from `contracts/openapi/insight.yaml`: the app's `generate` script adds it,
writing `src/lib/api/generated/insight.d.ts` (git-ignored).

## Helpers

`#lib/url-filters.ts` (extended):

```ts
ANALYTICS_RANGES: readonly AnalyticsRange[]     // ['7', '30', '90', 'custom']
DEFAULT_ANALYTICS_RANGE: AnalyticsRange         // '30'
readAnalyticsFilters(params: QueryParams, today: string): AnalyticsFilters   // resolves from/to
writeAnalyticsFilters(filters: AnalyticsFilters): URLSearchParams
```

`#lib/analytics.ts` (new): pure mappings from responses to `tp-trend-chart` props. They copy figures
and never compute one:

```ts
completionSeries(days: MemberDayFigure[] | TeamDayFigure[], label: string, colorIndex: number): TrendSeries
doneSeries(types: MemberActivityType[] | TeamActivityType[]): TrendSeries[]
streakSeries(types: MemberActivityType[]): TrendSeries[]
activityTypeColor(type: ActivityType): 1 | 2 | 3 | 4 | 5
anyWithheld(team: TeamAnalytics): boolean
```

A withheld figure becomes `{ value: null, withheld: true }`. A `null` completion rate becomes
`{ value: null }`.

## States on each page

| Area | `loading` | `unavailable` (503 or network) | `forbidden` (403) | Empty |
|---|---|---|---|---|
| Own section | Charts in `loading` | Charts in `unavailable` and a retry button; the team section still loads | – | No entries in the range: "Nothing logged in this period yet." and a link to `/habits` |
| Team section (both pages) | Charts in `loading` | As above; the own section unaffected | "You can't view this team's analytics." | Everything withheld: "Not enough contributors in this period yet. Figures appear once at least 3 people have logged." |
