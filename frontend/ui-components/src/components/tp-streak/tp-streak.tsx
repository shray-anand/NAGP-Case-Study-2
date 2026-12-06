// tp-streak (FR-013, specs/004 contracts/ui-components.md): a habit's current and longest streak
// in days. Every state has its own words, in a polite live region so an update is announced once.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';
import { SEPARATOR, STREAK_STATES } from './constants';
import { streakMessages as m } from './messages';
import type { StreakContent, StreakState } from './types';

/** A day count for display: a whole number of days, 0 or more. Anything else counts as 0. */
function days(value: unknown): number {
  return typeof value === 'number' && Number.isInteger(value) && value > 0 ? value : 0;
}

/** A habit's streak, with its best. */
@Component({
  tag: 'tp-streak',
  styleUrl: 'tp-streak.css',
  shadow: true,
})
export class TpStreak {
  /** The current streak in days. Negative or non-integer values render as 0. */
  @Prop() current: number = 0;

  /** The longest streak in days. Rendered as at least `current`. */
  @Prop() longest: number = 0;

  /** What to show: the streak, a loading text, or that streaks can't be read right now. */
  @Prop() state: StreakState = 'ready';

  /** Renders the state's words in the live region. */
  render(): VNode {
    const { variant, body } = this.content();
    return (
      <Host>
        <span class={`streak ${variant}`} part="streak" data-state={variant} role="status" aria-live="polite">
          {body}
        </span>
      </Host>
    );
  }

  /** The variant and its words for the current properties. */
  private content(): StreakContent {
    const state = STREAK_STATES.includes(this.state) ? this.state : 'ready';
    if (state === 'loading') {
      return {
        variant: 'loading',
        body: [<span class="dot" aria-hidden="true"></span>, <span class="text">{m.loading}</span>],
      };
    }
    if (state === 'unavailable') {
      return { variant: 'unavailable', body: [<span class="text">{m.unavailable}</span>] };
    }
    const current = days(this.current);
    const longest = Math.max(days(this.longest), current);
    if (longest === 0) {
      return { variant: 'none', body: [<span class="text">{m.none}</span>] };
    }
    return {
      variant: current > 0 ? 'active' : 'lapsed',
      body: [
        <span class="text current">{current > 0 ? m.current(current) : m.lapsed}</span>,
        <span class="separator" aria-hidden="true">
          {SEPARATOR}
        </span>,
        <span class="best" part="best">
          {m.best(longest)}
        </span>,
      ],
    };
  }
}
