// tp-button (FR-014, research R2): styles one slotted native <button> or <a>, so the app keeps form
// submission, `type`, `disabled` and the accessible name. Scoped: the control stays in the page.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';
import { DEFAULT_SIZE, DEFAULT_VARIANT } from './constants';
import type { ButtonSize, ButtonVariant } from './types';

/** One action, in one of four variants and two sizes. */
@Component({
  tag: 'tp-button',
  styleUrl: 'tp-button.css',
  scoped: true,
})
export class TpButton {
  /** How much the action stands out. */
  @Prop({ reflect: true }) variant: ButtonVariant = DEFAULT_VARIANT;

  /** `sm` for actions inside a row. */
  @Prop({ reflect: true }) size: ButtonSize = DEFAULT_SIZE;

  /** Renders the slotted control. */
  render(): VNode {
    return (
      <Host>
        <slot />
      </Host>
    );
  }
}
