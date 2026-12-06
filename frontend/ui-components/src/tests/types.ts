// Types shared by the library's own tests (conventions rule 3).

/** A colour token's single role (specs/009-ui-makeover-standards contracts/design-tokens.md). */
export type ColourRole = 'text' | 'graphic' | 'background' | 'decorative';

/** A foreground token, the background it sits on, and the ratio it must reach. */
export type ContrastPair = readonly [foreground: string, background: string, minimum: number];

/** Red, green and blue as linear-light values from 0 to 1. */
export type LinearRgb = readonly [number, number, number];

/** A 3×3 matrix over linear RGB, row by row. */
export type Matrix3 = readonly [LinearRgb, LinearRgb, LinearRgb];

/** One lint-rules fixture: where it would live, its text, and the rule it breaks, or null for none. */
export interface LintFixture {
  name: string;
  filePath: string;
  code: string;
  ruleId: string | null;
}

/** tp-trend-chart's properties as its spec passes them: unknown kinds, units and states on purpose. */
export interface TrendChartSpecProps {
  caption?: string;
  series?: import('../components/tp-trend-chart/types').TrendSeries[];
  kind?: string;
  max?: number;
  unit?: string;
  state?: string;
  emptyText?: string;
  withheldText?: string;
}

/** tp-leaderboard's properties as its spec passes them: unknown results and states on purpose. */
export interface LeaderboardSpecProps {
  rows?: import('../components/tp-leaderboard/types').LeaderboardRow[];
  ownTeamId?: string;
  results?: string;
  finalOn?: string;
  state?: string;
  caption?: string;
}

/** A ranked leaderboard row's figures in the spec; participants default to the minimum group. */
export interface RankedFigures {
  rank: number;
  percentComplete: number;
  score: number;
  participants?: number;
}

/** tp-progress-card's properties as its spec passes them: unknown states on purpose. */
export interface ProgressCardSpecProps {
  heading?: string;
  value?: number;
  valueText?: string;
  detail?: string;
  state?: string;
  href?: string;
}

/** tp-habit-card's properties as its spec passes them. */
export interface HabitCardSpecProps {
  heading?: string;
  activityType?: string;
  visibility?: 'private' | 'team-shared';
  status?: 'active' | 'completed' | 'archived';
  href?: string;
}
