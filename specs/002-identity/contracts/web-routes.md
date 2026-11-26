# Web routes and session handling

The routes this slice adds to the SvelteKit app, and the rules the app follows for sessions.
Navigation and guards are a convenience only. Every service enforces access itself
(constitution Principle I, FR-033).

## Routes

| Route | Group | Who can open it | Without a valid session | Notes |
|---|---|---|---|---|
| `/signin` | `(public)` | Anyone | Shown | A signed-in user goes to `/`. Accepts `?returnTo=` |
| `/register` | `(public)` | Anyone | Shown | A signed-in user goes to `/`. The team list comes from `GET /api/identity/teams` |
| `/` | `(app)` | Any role | → `/signin?returnTo=/` | Dashboard: display name, role and team |
| `/admin` | `(app)/admin` | admin | → sign-in | Links to teams and users. A non-admin goes to `/` |
| `/admin/teams` | `(app)/admin` | admin | → sign-in | Team list with member counts, plus the create form |
| `/admin/users` | `(app)/admin` | admin | → sign-in | User list with `team`, `role`, `status` and `page` filters reflected in the URL query (system design section 8). Has role, managed-team and status controls, and a note that changes apply at the user's next sign-in, within 60 minutes |

Any other path keeps slice 2's not-found page.

## Navigation per role

| Role | Links |
|---|---|
| employee | Home |
| manager | Home |
| admin | Home, Administration |

Later slices add their links (Habits, Challenges, Analytics, Team view) to the same per-role
table in `src/lib/navigation.ts`.

## Header

- **Signed in:** the display name, the role (from the session) and the team name, plus a
  **Sign out** button.
- **Signed out:** only the product name.

## Session rules

| Situation | App behaviour |
|---|---|
| Sign-in or registration succeeds | Store the session (data model section 9), load `GET /me`, go to `returnTo` if it's a safe path, otherwise `/` |
| Navigating while the session is expired | Clear it, then go to `/signin?returnTo=<path and query>` |
| Any API call that sent a token gets `401` | Same as above (FR-035) |
| `POST /sessions` gets `401` | Show the generic sign-in message. Not treated as an ended session |
| Sign out | Clear the session, then `goto('/signin', { replaceState: true })`. Back lands on a guarded route and redirects again |
| `returnTo` value | Used only if it starts with a single `/` and contains no scheme or backslash. Anything else becomes `/` |
| Form gets `400` | Show each `errors[field]` message under its field, plus a summary at the top (FR-036) |
| Form gets `409` or another problem | Show the problem's `detail`. Never a raw body or a status text |
| Network failure or `5xx` | "Something went wrong. Try again." with the correlation ID, for support |
