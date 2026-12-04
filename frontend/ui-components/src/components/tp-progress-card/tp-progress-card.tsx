import { Component, Host, Prop, h } from '@stencil/core';

export type ProgressCardState = 'ready' | 'loading' | 'unavailable';

const STATES: readonly ProgressCardState[] = ['ready', 'loading', 'unavailable'];

/**
 * A card with a heading, a progress ring and two lines of text (specs/005-challenges-leaderboards-badges
 * contracts/ui-components.md): a member's own progress in a challenge, or their team's standing.
 * The value line is a polite live region, so an update after logging is announced once.
 */
@Component({
  tag: 'tp-progress-card',
  styleUrl: 'tp-progress-card.css',
  shadow: true,
})
export class TpProgressCard {
  /** The card heading, for example the challenge name. Rendered as text. */
  @Prop() heading!: string;

  /** Progress from 0 to 100 for the ring. Out-of-range values are clamped; NaN counts as 0. */
  @Prop() value: number = 0;

  /** The main line, for example "4 of 15 days". */
  @Prop() valueText: string = '';

  /** The secondary line, for example "Rank 2 of 5". Left out when empty. */
  @Prop() detail: string = '';

  /** What to show: the values, a loading text, or that they can't be read right now. */
  @Prop() state: ProgressCardState = 'ready';

  /** When set, the heading links here. */
  @Prop() href?: string;

  private clamped(): number {
    const value = Number(this.value);
    return Number.isNaN(value) ? 0 : Math.min(100, Math.max(0, value));
  }

  render() {
    const state = STATES.includes(this.state) ? this.state : 'ready';
    const text = state === 'loading' ? 'Loading…' : state === 'unavailable' ? 'Temporarily unavailable' : this.valueText;
    const value = state === 'ready' ? this.clamped() : 0;
    const showDetail = state === 'ready' && this.detail !== '' && this.detail !== undefined && this.detail !== null;
    return (
      <Host>
        <article class={`card ${state}`} part="card">
          <h3 class="heading" part="heading">
            {this.href ? <a href={this.href}>{this.heading}</a> : this.heading}
          </h3>
          <div class="body">
            <tp-progress-ring value={value} label={`${this.heading}: ${text}`} size="sm" />
            <div class="lines">
              <p class="value" part="value" role="status" aria-live="polite">
                {text}
              </p>
              {showDetail ? (
                <p class="detail" part="detail">
                  {this.detail}
                </p>
              ) : null}
            </div>
          </div>
        </article>
      </Host>
    );
  }
}
