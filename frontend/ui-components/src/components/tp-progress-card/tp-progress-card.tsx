// tp-progress-card (FR-013, specs/005 contracts/ui-components.md): a heading, a progress ring and two
// lines, for a member's own progress in a challenge or their team's standing. The value line is a
// polite live region, so an update after logging is announced once.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';
import { CARD_STATES, MAX_VALUE, MIN_VALUE } from './constants';
import { progressCardMessages as m } from './messages';
import type { ProgressCardState } from './types';

/** One challenge's progress. */
@Component({
  tag: 'tp-progress-card',
  styleUrl: 'tp-progress-card.css',
  shadow: true,
})
export class TpProgressCard {
  /** The card heading, for example the challenge name. Rendered as text. */
  @Prop() heading!: string;

  /** Progress from 0 to 100 for the ring. Out-of-range values are clamped; NaN counts as 0. */
  @Prop() value: number = MIN_VALUE;

  /** The main line, for example "4 of 15 days". */
  @Prop() valueText: string = '';

  /** The secondary line, for example "Rank 2 of 5". Left out when empty. */
  @Prop() detail: string = '';

  /** What to show: the values, a loading text, or that they can't be read right now. */
  @Prop() state: ProgressCardState = 'ready';

  /** When set, the heading links here. */
  @Prop() href?: string;

  /** Renders the card in its state. */
  render(): VNode {
    const state = CARD_STATES.includes(this.state) ? this.state : 'ready';
    const text = state === 'loading' ? m.loading : state === 'unavailable' ? m.unavailable : this.valueText;
    const value = state === 'ready' ? this.clamped() : MIN_VALUE;
    const showDetail = state === 'ready' && Boolean(this.detail);
    return (
      <Host>
        <article class={`card ${state}`} part="card">
          <h3 class="heading" part="heading">
            {this.href ? <a href={this.href}>{this.heading}</a> : this.heading}
          </h3>
          <div class="body">
            <tp-progress-ring value={value} label={m.ringLabel(this.heading, text)} size="sm" />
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

  /** The value within the range; NaN counts as the minimum. */
  private clamped(): number {
    const value = Number(this.value);
    return Number.isNaN(value) ? MIN_VALUE : Math.min(MAX_VALUE, Math.max(MIN_VALUE, value));
  }
}
