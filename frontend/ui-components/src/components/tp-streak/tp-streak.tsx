import { Component, Host, Prop, h } from '@stencil/core';

export type StreakState = 'ready' | 'loading' | 'unavailable';

const STATES: readonly StreakState[] = ['ready', 'loading', 'unavailable'];

/** A day count for display: a whole number of days, 0 or more. Anything else counts as 0. */
function days(value: unknown): number {
  return typeof value === 'number' && Number.isInteger(value) && value > 0 ? value : 0;
}

/** "1 day", "5 days". */
function dayCount(count: number): string {
  return count === 1 ? '1 day' : `${count} days`;
}

/**
 * A habit's current and longest streak in days (specs/004-event-pipeline-streaks
 * contracts/ui-components.md). Every state has its own words, so colour is never the only signal,
 * and the text sits in a polite live region so an update after logging is announced once.
 */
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

  private content() {
    const state = STATES.includes(this.state) ? this.state : 'ready';
    if (state === 'loading') {
      return {
        variant: 'loading',
        body: [
          <span class="dot" aria-hidden="true"></span>,
          <span class="text">Checking streak…</span>,
        ],
      };
    }
    if (state === 'unavailable') {
      return { variant: 'unavailable', body: [<span class="text">Streak temporarily unavailable</span>] };
    }

    const current = days(this.current);
    const longest = Math.max(days(this.longest), current);
    if (longest === 0) {
      return { variant: 'none', body: [<span class="text">No streak yet</span>] };
    }
    return {
      variant: current > 0 ? 'active' : 'lapsed',
      body: [
        <span class="text current">{current > 0 ? `${current}-day streak` : 'No current streak'}</span>,
        <span class="separator" aria-hidden="true">
          ·
        </span>,
        <span class="best" part="best">{`Best: ${dayCount(longest)}`}</span>,
      ],
    };
  }

  render() {
    const { variant, body } = this.content();
    return (
      <Host>
        <span class={`streak ${variant}`} part="streak" data-state={variant} role="status" aria-live="polite">
          {body}
        </span>
      </Host>
    );
  }
}
