import { Component, Host, Prop, h } from '@stencil/core';
import { formatDate } from '../../utils/dates';

/**
 * One badge in a member's collection (specs/005-challenges-leaderboards-badges
 * contracts/ui-components.md): earned with its date, or not earned yet. The two states differ in
 * their words, not just their colours. Name and description are rendered as text.
 */
@Component({
  tag: 'tp-badge',
  styleUrl: 'tp-badge.css',
  shadow: true,
})
export class TpBadge {
  /** The badge name. */
  @Prop() name!: string;

  /** What the badge asks for. */
  @Prop() description!: string;

  /** `YYYY-MM-DD` when the member earned it; absent or empty when not earned yet. */
  @Prop() earnedOn?: string;

  render() {
    const earned = typeof this.earnedOn === 'string' && this.earnedOn !== '';
    return (
      <Host>
        <article class={`badge ${earned ? 'earned' : 'locked'}`} part="badge">
          <h3 class="name" part="name">
            {this.name}
          </h3>
          <p class="status" part="status">
            {earned ? `Earned ${formatDate(this.earnedOn as string)}` : 'Not earned yet'}
          </p>
          <p class="description" part="description">
            {this.description}
          </p>
        </article>
      </Host>
    );
  }
}
