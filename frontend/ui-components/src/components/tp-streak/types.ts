// tp-streak's types (contracts/ui-components.md: unchanged since specs/004).
import type { VNode } from '@stencil/core';

/** What the component shows: the streak, a loading text, or that streaks can't be read. */
export type StreakState = 'ready' | 'loading' | 'unavailable';

/** The rendered variant, also exposed as `data-state`. */
export type StreakVariant = 'none' | 'active' | 'lapsed' | 'loading' | 'unavailable';

/** A variant and the nodes that say it. */
export interface StreakContent {
  variant: StreakVariant;
  body: VNode[];
}
