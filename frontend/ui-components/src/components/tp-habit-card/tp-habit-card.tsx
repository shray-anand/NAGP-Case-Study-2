// tp-habit-card (FR-013, specs/003 and specs/004 contracts/ui-components.md): one habit's name,
// activity type, visibility and status, a `streak` slot, a description slot and a default slot,
// which takes the week ribbon. The name is rendered as text, never as HTML.
import { Component, Element, Host, Prop, State, h, type VNode } from '@stencil/core';
import { DEFAULT_STATUS, DEFAULT_VISIBILITY, SEPARATOR, STREAK_SLOT } from './constants';
import { habitCardMessages as m } from './messages';
import type { HabitCardStatus, HabitCardVisibility } from './types';

/** One habit, without a box: hierarchy comes from type and spacing. */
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
  @Prop() visibility: HabitCardVisibility = DEFAULT_VISIBILITY;

  /** The habit's status, shown through tp-status-badge. */
  @Prop() status: HabitCardStatus = DEFAULT_STATUS;

  /** When set, the heading links here. */
  @Prop() href?: string;

  /** The host, read for the streak slot's first state. */
  @Element() el!: HTMLElement;

  /** Whether anything is in the `streak` slot. An empty slot takes no space, not even the grid gap. */
  @State() hasStreak = false;

  /** Reads whether a streak was slotted before the first render. */
  componentWillLoad(): void {
    this.hasStreak = Array.from(this.el.children).some((child) => child.getAttribute('slot') === STREAK_SLOT);
  }

  /** Renders the card. */
  render(): VNode {
    const visibility = m.visibility[this.visibility] ?? m.visibility[DEFAULT_VISIBILITY];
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
              {SEPARATOR}
            </span>
            <span class="visibility">{visibility}</span>
          </p>
          <div class="streak" hidden={!this.hasStreak}>
            <slot name={STREAK_SLOT} onSlotchange={(event: Event) => this.streakSlotChanged(event)} />
          </div>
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

  /** Follows the streak slot as the app adds or removes its tp-streak. */
  private streakSlotChanged(event: Event): void {
    this.hasStreak = (event.target as HTMLSlotElement).assignedElements().length > 0;
  }
}
