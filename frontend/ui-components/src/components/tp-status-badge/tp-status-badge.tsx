import { Component, Host, Prop, h } from '@stencil/core';

export type BadgeStatus = 'done' | 'missed' | 'unlogged' | 'active' | 'completed' | 'archived';

/** The default text per status. The text is always shown, so colour is never the only signal. */
const LABELS: Record<BadgeStatus, string> = {
  done: 'Done',
  missed: 'Missed',
  unlogged: 'Not logged',
  active: 'Active',
  completed: 'Completed',
  archived: 'Archived',
};

/**
 * A status pill for an activity day or a habit (specs/003-habits-activity-logging
 * contracts/ui-components.md). Colours come from the --tp-color-status-* tokens.
 */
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

  private known(): BadgeStatus {
    return Object.hasOwn(LABELS, this.status) ? this.status : 'unlogged';
  }

  render() {
    const status = this.known();
    return (
      <Host>
        <span class={`badge ${status}`} part="badge" data-status={status}>
          {this.label || LABELS[status]}
        </span>
      </Host>
    );
  }
}
