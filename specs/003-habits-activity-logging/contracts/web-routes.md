# Web routes

The routes this slice adds to the SvelteKit app. They all sit in the `(app)` group, so slice 3's
guard applies: without a valid session the app goes to `/signin?returnTo=<path and query>`
([slice 3 web routes](../../002-identity/contracts/web-routes.md)). Navigation is a convenience
only. Both services enforce access themselves (constitution Principle I).

## Routes

| Route | Who can open it | Content | URL query (filters, FR-030) |
|---|---|---|---|
| `/` | Any role | **Changed.** Adds "Today": each active habit as a `tp-habit-card` with today's `tp-status-badge` and **Done** and **Missed** buttons, plus `tp-progress-ring` showing done today out of active habits (FR-029). With no habits, a link to `/habits/new` | – |
| `/habits` | Any role | Own habits as `tp-habit-card`s with search, activity-type and status filters, paging, and **New habit**. Links to each habit, to `/habits/team` and to `/habits/history` | `q`, `type`, `status` (repeatable; default active and completed), `page` |
| `/habits/new` | Any role | Create form: name, description, activity type, visibility (default private). On success, go to `/habits/<id>` | – |
| `/habits/[habitId]` | Any role (the API decides) | **Owner:** edit form (activity type shown but not editable), **Mark completed** and **Archive** with confirmation, and a strip of the loggable days with **Done** / **Missed** for each (research R12). Completed and archived habits show the strip read-only. **Teammate:** read-only view, no controls. **404 from the API:** "This habit doesn't exist or isn't shared with you." | – |
| `/habits/team` | Any role | Teammates' shared habits as read-only `tp-habit-card`s, with search and activity-type filters | `q`, `type`, `page` |
| `/habits/history` | Any role | Own entries, newest first: day, habit name, activity type, `tp-status-badge`. Filters for activity type, status, habit and date range (default the last 30 days) | `type`, `status`, `habit`, `from`, `to`, `page` |

Any other path keeps slice 2's not-found page.

## Navigation per role

| Role | Links |
|---|---|
| employee | Home, Habits |
| manager | Home, Habits |
| admin | Home, Habits, Administration |

## Behaviour

| Situation | App behaviour |
|---|---|
| A filter or search changes | Update the list at once (search debounced 250 ms) and write the filters to the URL with `goto(url, { replace: true, reset: false })`, so Back doesn't step through every keystroke and focus stays in the field |
| The page loads or reloads with a query | Initialise the filters from `page.url.searchParams`. Unknown values fall back to the defaults |
| A day control succeeds | Show the stored status from the response. The dashboard ring recomputes from its `$derived` count |
| A day control gets `503` | Keep the previous status and show "Couldn't save. Try again." with a **Retry** button (FR-031) |
| A day control gets `409` | Show the problem's `detail` ("This habit is no longer active") and reload the habit |
| A form gets `400` | Show each `errors[field]` under its field, plus a summary (slice 3) |
| Any call gets `401` | Slice 3: clear the session, go to sign-in, return afterwards |
| Today | `dates.ts` `localToday()` from the device clock. The day strip offers `loggableDays(createdAt, localToday())`: today and the previous 7 days, not before the local date of `createdAt` |
| Habit names in history | Loaded once per visit from `GET /api/habits` with all three statuses, every page, and joined by `habitId` (research R13) |
