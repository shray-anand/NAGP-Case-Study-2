import { Component, Host, Prop, h } from '@stencil/core';

export type HabitCardVisibility = 'private' | 'team-shared';
export type HabitCardStatus = 'active' | 'completed' | 'archived';

const VISIBILITY_LABELS: Record<HabitCardVisibility, string> = {
  private: 'Private',
  'team-shared': 'Shared with team',
};

/**
 * One habit: its name, activity type, visibility and status, with a slot for actions such as the
 * dashboard's Done and Missed buttons (specs/003-habits-activity-logging contracts/ui-components.md).
 * The name is rendered as text, never as HTML.
 */
@Component({
  tag: 'tp-habit-card',
  styleUrl: 'tp-habit-card.css',
  shadow: true,
})
export class TpHabitCard {
  /** The habit name. */
  @Prop() heading!: string;

  /** The activity type's display label, chosen by the app. */
  @Prop() activityType!: string;

  /** Who can see the habit. */
  @Prop() visibility: HabitCardVisibility = 'private';

  /** The habit's status, shown through tp-status-badge. */
  @Prop() status: HabitCardStatus = 'active';

  /** When set, the heading links here. */
  @Prop() href?: string;

  render() {
    const visibility = VISIBILITY_LABELS[this.visibility] ?? VISIBILITY_LABELS.private;
    return (
      <Host>
        <article class="card" part="card">
          <header class="top">
            <h3 class="heading" part="heading">
              {this.href ? <a href={this.href}>{this.heading}</a> : this.heading}
            </h3>
            <tp-status-badge status={this.status} />
          </header>
          <p class="meta" part="meta">
            <span class="type">{this.activityType}</span>
            <span class="separator" aria-hidden="true">
              ·
            </span>
            <span class="visibility">{visibility}</span>
          </p>
          <div class="description">
            <slot name="description" />
          </div>
          <div class="actions">
            <slot />
          </div>
        </article>
      </Host>
    );
  }
}
