// tp-status-badge (FR-013, specs/003 contracts/ui-components.md): a day's or a habit's status in
// words, on its status colours. Tag, properties and part unchanged; only the styles are new.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';
import { FALLBACK_STATUS } from './constants';
import { statusBadgeMessages } from './messages';
import type { BadgeStatus } from './types';

/** A status label for an activity day or a habit. Colours come from the --tp-color-status-* tokens. */
@Component({
  tag: 'tp-status-badge',
  styleUrl: 'tp-status-badge.css',
  shadow: true,
})
export class TpStatusBadge {
  /** The status. An unknown value renders as `unlogged`. */
  @Prop() status!: BadgeStatus;

  /** Replaces the visible text, for example "Done today". */
  @Prop() label?: string;

  /** Renders the status's text in its colours. */
  render(): VNode {
    const status = this.known();
    return (
      <Host>
        <span class={`badge ${status}`} part="badge" data-status={status}>
          {this.label || statusBadgeMessages[status]}
        </span>
      </Host>
    );
  }

  /** The status, or the fallback when it isn't one of the six. */
  private known(): BadgeStatus {
    return Object.hasOwn(statusBadgeMessages, this.status) ? this.status : FALLBACK_STATUS;
  }
}
