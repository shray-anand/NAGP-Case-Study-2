// tp-empty-state (FR-007): says why an area is empty and offers the next step through one slotted
// link or button.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';

/** An empty area's message and next step. */
@Component({
  tag: 'tp-empty-state',
  styleUrl: 'tp-empty-state.css',
  scoped: true,
})
export class TpEmptyState {
  /** Why the area is empty, in one or two sentences. */
  @Prop() message!: string;

  /** Renders the message and the action. */
  render(): VNode {
    return (
      <Host>
        <p class="message">{this.message}</p>
        <div class="action">
          <slot name="action" />
        </div>
      </Host>
    );
  }
}
