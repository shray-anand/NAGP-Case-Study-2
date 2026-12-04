// Svelte template typings for the library's elements (research R13). Svelte apps reference this
// file with: /// <reference types="@teampulse/ui-components/svelte" />
import type { HTMLAttributes } from 'svelte/elements';

declare module 'svelte/elements' {
  export interface SvelteHTMLElements {
    'tp-progress-ring': HTMLAttributes<HTMLElement> & {
      /** Progress from 0 to 100; clamped, NaN counts as 0. */
      value?: number;
      /** The accessible name, for example "Weekly goal". */
      label: string;
      /** Visual size only. */
      size?: 'sm' | 'md' | 'lg';
    };
    'tp-status-badge': HTMLAttributes<HTMLElement> & {
      /** The status; an unknown value renders as "unlogged". */
      status: 'done' | 'missed' | 'unlogged' | 'active' | 'completed' | 'archived';
      /** Replaces the visible text, for example "Done today". */
      label?: string;
    };
    'tp-habit-card': HTMLAttributes<HTMLElement> & {
      /** The habit name, rendered as text. */
      heading: string;
      /** The activity type's display label. */
      'activity-type'?: string;
      activityType?: string;
      /** Who can see the habit. */
      visibility?: 'private' | 'team-shared';
      /** The habit's status. */
      status?: 'active' | 'completed' | 'archived';
      /** When set, the heading links here. */
      href?: string;
    };
    'tp-streak': HTMLAttributes<HTMLElement> & {
      /** The current streak in days; negative or non-integer values render as 0. */
      current?: number;
      /** The longest streak in days; rendered as at least `current`. */
      longest?: number;
      /** What to show. */
      state?: 'ready' | 'loading' | 'unavailable';
    };
    // Without the base `results` attribute (a legacy <input type=search> number), which this prop replaces.
    'tp-leaderboard': Omit<HTMLAttributes<HTMLElement>, 'results'> & {
      /** The standings in display order: the service's TeamStanding plus a team name. Set as a property. */
      rows?: Array<{
        teamId: string;
        teamName: string;
        ranked: boolean;
        rank: number | null;
        percentComplete: number | null;
        score: number | null;
        participants: number | null;
      }>;
      /** The viewer's team, highlighted and marked "Your team". */
      'own-team-id'?: string | null;
      ownTeamId?: string | null;
      /** Whether the standings can still change. */
      results?: 'notStarted' | 'live' | 'provisional' | 'final';
      /** YYYY-MM-DD: the day results become final. */
      'final-on'?: string;
      finalOn?: string;
      /** What to show. */
      state?: 'ready' | 'loading' | 'unavailable';
      /** The table caption. Default "Team standings". */
      caption?: string;
    };
    'tp-progress-card': HTMLAttributes<HTMLElement> & {
      /** The card heading, rendered as text. */
      heading: string;
      /** Progress from 0 to 100 for the ring; clamped. */
      value?: number;
      /** The main line, for example "4 of 15 days". */
      'value-text'?: string;
      valueText?: string;
      /** The secondary line; left out when empty. */
      detail?: string;
      /** What to show. */
      state?: 'ready' | 'loading' | 'unavailable';
      /** When set, the heading links here. */
      href?: string;
    };
    'tp-badge': HTMLAttributes<HTMLElement> & {
      /** The badge name. */
      name: string;
      /** What the badge asks for. */
      description: string;
      /** YYYY-MM-DD when earned; absent when not earned yet. */
      'earned-on'?: string | null;
      earnedOn?: string | null;
    };
  }
}

export {};
