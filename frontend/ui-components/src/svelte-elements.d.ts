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
  }
}

export {};
