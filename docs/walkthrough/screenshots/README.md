# Walkthrough screenshots

**Demo recording:** the walkthrough is also recorded against the AWS deployment, in two parts, in
[this Google Drive folder](https://drive.google.com/drive/folders/1QeiOpMDrS7UDgWXSfog9AczA3R8vySV7?usp=sharing). Part 1 (about 10 minutes) is the app as an employee uses it.
Part 2 (about 9 minutes) shows the administrator's pages and the AWS deployment in the console.
The video files are kept out of the repository.

Screenshots of every page in the current design (slice 10, FR-008 and FR-029). Capture them by hand
from the AWS deployment: deploy as `docs/deployment/aws.md` describes, and open the app at the
`AppUrl` output that `npm run deploy -w @teampulse/aws` prints. Capture each page twice, at 1440 px
and at 360 px wide (browser developer tools, responsive mode). Save each file as named below, in
this folder, with `1440` or `360` in place of `<width>`.

Before you start:
- Sign in as the initial administrator, `admin@teampulse.local`. Its password is in Secrets
  Manager: `deploy` prints the command, and `docs/deployment/aws.md` ("The administrator's
  password") shows it.
- Register two members of one team, "Eve" (employee) and "Max". Make Max the team's manager on
  `/admin/users`.
- As Eve, create two habits ("Drink water" with hydration, shared with the team, and "Evening walk"
  with exercise). Mark three days in a row as done on one of them and one day as missed.
- As the administrator, create one challenge of the exercise type that is active today. Eve joins
  it.
- For a team figure that isn't withheld, the team needs 3 members who logged. With fewer, the team
  view shows the withheld text, which is the "withheld" row below.

Capture a full page, scrolled to the top. Don't show the browser's address bar or bookmarks, so the
CloudFront domain stays out of the images.

| File | Page | Role | State it must show |
|---|---|---|---|
| `01-signin-<width>.png` | `/signin` | visitor | the form, empty |
| `02-signin-error-<width>.png` | `/signin` | visitor | the summary and both field errors after sending an empty form |
| `03-register-<width>.png` | `/register` | visitor | the form with the team list loaded |
| `04-dashboard-<width>.png` | `/` | Eve | "Today" with both habits, a week ribbon with a band of done days, streaks and the Challenges section |
| `05-habits-<width>.png` | `/habits` | Eve | the filters and both habit cards with their ribbons |
| `06-habit-new-<width>.png` | `/habits/new` | Eve | the form with its hints |
| `07-habit-detail-<width>.png` | `/habits/<id>` of "Drink water" | Eve | the status, the streak, the week ribbon with a day selected, and the edit form |
| `08-habit-dialog-<width>.png` | `/habits/<id>` | Eve | the "Archive this habit?" dialog open |
| `09-habits-team-<width>.png` | `/habits/team` | Eve | the team's shared habits |
| `10-history-<width>.png` | `/habits/history` | Eve | the filters and the entries of the last 30 days |
| `11-challenges-<width>.png` | `/challenges` | Eve | the filters and the list with the joined challenge |
| `12-challenge-detail-<width>.png` | `/challenges/<id>` | Eve | "You're taking part", the progress card and the leaderboard |
| `13-badges-<width>.png` | `/challenges/badges` | Eve | the collection with "First step" earned |
| `14-analytics-<width>.png` | `/analytics` | Eve | the summary, the three charts and "Your team" |
| `15-manager-<width>.png` | `/manager` | Max | the team summary and the three charts, or the withheld text |
| `16-manager-withheld-<width>.png` | `/manager` | Max | a range or type with fewer than 3 contributors: the withheld summary |
| `17-admin-<width>.png` | `/admin` | administrator | the three areas |
| `18-admin-users-<width>.png` | `/admin/users` | administrator | the filters, the accounts and the "Change Eve's role?" dialog open |
| `19-admin-teams-<width>.png` | `/admin/teams` | administrator | the create form and the teams with their member counts |
| `20-admin-challenges-<width>.png` | `/admin/challenges` | administrator | the create form and the challenges list |
| `21-not-found-<width>.png` | `/no-such-page` | Eve | the error page with its link home |
| `22-menu-360.png` | `/` | Eve | 360 px only: the navigation menu open |

When you are done, the folder holds 43 files: 21 pages at both widths, plus the menu at 360 px.
