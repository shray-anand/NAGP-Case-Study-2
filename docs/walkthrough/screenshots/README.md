# Walkthrough screenshots

**Demo recording:** the walkthrough is also recorded against the AWS deployment, in two parts, in
[this Google Drive folder](https://drive.google.com/drive/folders/1QeiOpMDrS7UDgWXSfog9AczA3R8vySV7?usp=sharing). Part 1 (about 10 minutes) is the app as an employee uses it.
Part 2 (about 9 minutes) shows the administrator's pages and the AWS deployment in the console.
The video files are kept out of the repository.

Screenshots of every page in the current design (slice 10, FR-008 and FR-029), each at 1440 px and
at 360 px wide. The ones in this folder were taken on 2026-12-08 from the local Compose stack, which
runs the same build as the AWS deployment, with the demo data below: the teams "Platform Crew" (Eve,
Max as its manager, Ana, Raj and Lena) and "Design Studio" (Omar, Priya and Kai), a week of logged
days, and the challenge "December step-up" joined by both teams. To retake them from the AWS
deployment, deploy as `docs/deployment/aws.md` describes and open the app at the `AppUrl` output
that `npm run deploy -w @teampulse/aws` prints. Capture each page twice, at 1440 px and at 360 px
wide (browser developer tools, responsive mode). Save each file as named below, in this folder, with
`1440` or `360` in place of `<width>`.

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

| File | Page | Role | State it must show | Screenshots |
|---|---|---|---|---|
| `01-signin-<width>.png` | `/signin` | visitor | the form, empty | [1440](01-signin-1440.png) · [360](01-signin-360.png) |
| `02-signin-error-<width>.png` | `/signin` | visitor | the summary and both field errors after sending an empty form | [1440](02-signin-error-1440.png) · [360](02-signin-error-360.png) |
| `03-register-<width>.png` | `/register` | visitor | the form with the team list loaded | [1440](03-register-1440.png) · [360](03-register-360.png) |
| `04-dashboard-<width>.png` | `/` | Eve | "Today" with both habits, a week ribbon with a band of done days, streaks and the Challenges section | [1440](04-dashboard-1440.png) · [360](04-dashboard-360.png) |
| `05-habits-<width>.png` | `/habits` | Eve | the filters and both habit cards with their ribbons | [1440](05-habits-1440.png) · [360](05-habits-360.png) |
| `06-habit-new-<width>.png` | `/habits/new` | Eve | the form with its hints | [1440](06-habit-new-1440.png) · [360](06-habit-new-360.png) |
| `07-habit-detail-<width>.png` | `/habits/<id>` of "Drink water" | Eve | the status, the streak, the week ribbon with a day selected, and the edit form | [1440](07-habit-detail-1440.png) · [360](07-habit-detail-360.png) |
| `08-habit-dialog-<width>.png` | `/habits/<id>` | Eve | the "Archive this habit?" dialog open | [1440](08-habit-dialog-1440.png) · [360](08-habit-dialog-360.png) |
| `09-habits-team-<width>.png` | `/habits/team` | Eve | the team's shared habits | [1440](09-habits-team-1440.png) · [360](09-habits-team-360.png) |
| `10-history-<width>.png` | `/habits/history` | Eve | the filters and the entries of the last 30 days | [1440](10-history-1440.png) · [360](10-history-360.png) |
| `11-challenges-<width>.png` | `/challenges` | Eve | the filters and the list with the joined challenge | [1440](11-challenges-1440.png) · [360](11-challenges-360.png) |
| `12-challenge-detail-<width>.png` | `/challenges/<id>` | Eve | "You're taking part", the progress card and the leaderboard | [1440](12-challenge-detail-1440.png) · [360](12-challenge-detail-360.png) |
| `13-badges-<width>.png` | `/challenges/badges` | Eve | the collection with "First step" earned | [1440](13-badges-1440.png) · [360](13-badges-360.png) |
| `14-analytics-<width>.png` | `/analytics` | Eve | the summary, the three charts and "Your team" | [1440](14-analytics-1440.png) · [360](14-analytics-360.png) |
| `15-manager-<width>.png` | `/manager` | Max | the team summary and the three charts, or the withheld text | [1440](15-manager-1440.png) · [360](15-manager-360.png) |
| `16-manager-withheld-<width>.png` | `/manager` | Max | a range or type with fewer than 3 contributors: the withheld summary | [1440](16-manager-withheld-1440.png) · [360](16-manager-withheld-360.png) |
| `17-admin-<width>.png` | `/admin` | administrator | the three areas | [1440](17-admin-1440.png) · [360](17-admin-360.png) |
| `18-admin-users-<width>.png` | `/admin/users` | administrator | the filters, the accounts and the "Change Eve's role?" dialog open | [1440](18-admin-users-1440.png) · [360](18-admin-users-360.png) |
| `19-admin-teams-<width>.png` | `/admin/teams` | administrator | the create form and the teams with their member counts | [1440](19-admin-teams-1440.png) · [360](19-admin-teams-360.png) |
| `20-admin-challenges-<width>.png` | `/admin/challenges` | administrator | the create form and the challenges list | [1440](20-admin-challenges-1440.png) · [360](20-admin-challenges-360.png) |
| `21-not-found-<width>.png` | `/no-such-page` | Eve | the error page with its link home | [1440](21-not-found-1440.png) · [360](21-not-found-360.png) |
| `22-menu-360.png` | `/` | Eve | 360 px only: the navigation menu open | [360](22-menu-360.png) |

The folder holds 43 files: 21 pages at both widths, plus the menu at 360 px.
