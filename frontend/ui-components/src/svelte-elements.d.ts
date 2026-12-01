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
  }
}

export {};
