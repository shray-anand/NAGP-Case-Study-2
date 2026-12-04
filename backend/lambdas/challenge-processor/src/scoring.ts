// The challenge scoring rules (backend/services/challenge/scoring-rules/README.md,
// specs/005-challenges-leaderboards-badges data-model.md section 10, research R7). Pure functions on
// `YYYY-MM-DD` dates: no time zone, no clock. Tested against the shared cases.json (tasks T044).

export type DayStatusValue = 'done' | 'missed';

/** The enrollment copy a progress item keeps (data-model.md section 6). */
export interface Enrollment {
  joinedOn: string;
  startDate: string;
  endDate: string;
  target: number;
  activityType: string;
}

/** One habit's current status on one day (data-model.md section 5). */
export interface DayRecord {
  date: string;
  habitId: string;
  activityType: string;
  status: DayStatusValue;
}

/** A team standing's figures (data-model.md section 7). */
export interface StandingValues {
  target: number;
  participants: number;
  score: number;
  cappedDays: number;
  percentComplete: number;
}

const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;
const MS_PER_DAY = 24 * 60 * 60 * 1000;

/** The day number of a `YYYY-MM-DD` date (days since 1970-01-01). */
export function dayNumber(date: string): number {
  const match = ISO_DATE.exec(date);
  if (!match) {
    throw new Error(`Not a YYYY-MM-DD date: ${date}`);
  }
  return Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])) / MS_PER_DAY;
}

/** `date` plus `days`, as `YYYY-MM-DD`. */
export function addDays(date: string, days: number): string {
  return new Date((dayNumber(date) + days) * MS_PER_DAY).toISOString().slice(0, 10);
}

/** The first day of the counting window: `max(joinedOn, startDate)`. ISO dates compare as text. */
export function windowStart(enrollment: Pick<Enrollment, 'joinedOn' | 'startDate'>): string {
  return enrollment.joinedOn > enrollment.startDate ? enrollment.joinedOn : enrollment.startDate;
}

/** Whether `date` is inside the counting window, both ends included. */
export function inWindow(date: string, enrollment: Pick<Enrollment, 'joinedOn' | 'startDate' | 'endDate'>): boolean {
  return date >= windowStart(enrollment) && date <= enrollment.endDate;
}

/** The dates on which at least one habit of `activityType` is done (a done day, section 5). */
export function doneDates(days: readonly DayRecord[], activityType: string): Set<string> {
  const done = new Set<string>();
  for (const day of days) {
    if (day.activityType === activityType && day.status === 'done') {
      done.add(day.date);
    }
  }
  return done;
}

/** The counted days of an enrollment, in date order, from the current day statuses. */
export function countedDates(enrollment: Enrollment, days: readonly DayRecord[]): string[] {
  return [...doneDates(days, enrollment.activityType)].filter((date) => inWindow(date, enrollment)).sort();
}

/** A member's `percentComplete`: `floor(100 × min(countedDays, target) / target)`. */
export function memberPercent(countedDays: number, target: number): number {
  return Math.floor((100 * Math.min(countedDays, target)) / target);
}

/** A team's `percentComplete`: `floor(100 × cappedDays / (participants × target))`; 0 with no participants. */
export function teamPercent(cappedDays: number, participants: number, target: number): number {
  return participants === 0 ? 0 : Math.floor((100 * cappedDays) / (participants * target));
}

/** The `target`-th counted day in date order, or undefined while the target isn't reached. */
export function reachedTargetOn(sortedCountedDates: readonly string[], target: number): string | undefined {
  return sortedCountedDates.length >= target ? sortedCountedDates[target - 1] : undefined;
}

/** A standing with no participants yet. */
export function emptyStanding(target: number): StandingValues {
  return { target, participants: 0, score: 0, cappedDays: 0, percentComplete: 0 };
}

/**
 * The standing after one member's `countedDays` goes from `previous` to `next` (section 7's update
 * rule). `joining` adds the member as a participant, with `previous` 0.
 */
export function applyMemberChange(standing: StandingValues, previous: number, next: number, joining: boolean): StandingValues {
  const { target } = standing;
  const participants = standing.participants + (joining ? 1 : 0);
  const score = standing.score + next - previous;
  const cappedDays = standing.cappedDays + Math.min(next, target) - Math.min(previous, target);
  return { target, participants, score, cappedDays, percentComplete: teamPercent(cappedDays, participants, target) };
}

/** A standing computed at once from every participant's `countedDays`. */
export function teamStanding(target: number, memberCountedDays: readonly number[]): StandingValues {
  const score = memberCountedDays.reduce((sum, n) => sum + n, 0);
  const cappedDays = memberCountedDays.reduce((sum, n) => sum + Math.min(n, target), 0);
  const participants = memberCountedDays.length;
  return { target, participants, score, cappedDays, percentComplete: teamPercent(cappedDays, participants, target) };
}

/** Whether a standing change is one `ChallengeProgressUpdated` reports: `score`, `participants` or `percentComplete`. */
export function standingChanged(before: StandingValues, after: StandingValues): boolean {
  return (
    before.score !== after.score || before.participants !== after.participants || before.percentComplete !== after.percentComplete
  );
}

/**
 * Whether a change replaces the stored status of the same habit on the same day (section 5, slice
 * 5's rule): a later `occurredAt` wins, and on a tie the greater `eventId`. Times compare to the
 * microsecond, as Tracking stamps them.
 */
export function isNewerChange(
  incoming: { occurredAt: string; eventId: string },
  stored: { changedAt: string; eventId: string },
): boolean {
  const incomingTime = microseconds(incoming.occurredAt);
  const storedTime = microseconds(stored.changedAt);
  if (incomingTime !== storedTime) {
    return incomingTime > storedTime;
  }
  return incoming.eventId > stored.eventId;
}

/** An ISO 8601 timestamp as microseconds since the epoch; digits past the 6th are ignored. */
function microseconds(timestamp: string): number {
  const fraction = /\.(\d+)/.exec(timestamp)?.[1] ?? '';
  return Date.parse(timestamp) * 1000 + Number(fraction.slice(3, 6).padEnd(3, '0'));
}
