// tp-badge (FR-013, specs/005 contracts/ui-components.md): one badge in a member's collection,
// earned with its date or not earned yet. Name and description are rendered as text.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';
import { formatDate } from '../../utils/dates';
import { badgeMessages as m } from './messages';
import type { BadgeState } from './types';

/** A badge and whether the member has earned it. */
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

  /** Renders the badge in its state. */
  render(): VNode {
    const earnedOn = typeof this.earnedOn === 'string' && this.earnedOn !== '' ? this.earnedOn : null;
    const state: BadgeState = earnedOn ? 'earned' : 'locked';
    return (
      <Host>
        <article class={`badge ${state}`} part="badge">
          <h3 class="name" part="name">
            {this.name}
          </h3>
          <p class="status" part="status">
            {earnedOn ? m.earnedOn(formatDate(earnedOn)) : m.notEarned}
          </p>
          <p class="description" part="description">
            {this.description}
          </p>
        </article>
      </Host>
    );
  }
}
