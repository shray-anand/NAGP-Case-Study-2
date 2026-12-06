// tp-form-field (FR-014, FR-018, research R2): lays out one slotted native control with its label,
// hint and error. Light DOM, so `for`, `aria-describedby` and autofill reach the app's own control.
import { Component, Element, Host, Prop, h, type VNode } from '@stencil/core';
import { ERROR_SUFFIX, HINT_SUFFIX } from './constants';
import { formFieldMessages } from './messages';
import type { ControlDescription } from './types';

/** A labelled control with its hint and error. */
@Component({
  tag: 'tp-form-field',
  styleUrl: 'tp-form-field.css',
  scoped: true,
})
export class TpFormField {
  @Element() el!: HTMLElement;

  /** The visible label, rendered as `<label for={controlId}>`. */
  @Prop() label!: string;

  /** The slotted control's `id`. */
  @Prop() controlId!: string;

  /** Help shown under the label; linked to the control. */
  @Prop() hint: string | null = null;

  /** The field's error; linked to the control, which is then marked invalid. */
  @Prop() error: string | null = null;

  /** Adds the visible "required" text. */
  @Prop() required = false;

  /** The text shown for a required field. */
  @Prop() requiredText: string = formFieldMessages.required;

  /** Links the slotted control to the hint and error after every render. */
  componentDidRender(): void {
    const control = this.el.querySelector(`[id="${this.controlId}"]`);
    if (!control) {
      return;
    }
    const { describedBy, invalid } = this.describe();
    if (describedBy) {
      control.setAttribute('aria-describedby', describedBy);
    } else {
      control.removeAttribute('aria-describedby');
    }
    control.setAttribute('aria-invalid', String(invalid));
  }

  /** Renders the label, hint, control and error. */
  render(): VNode {
    return (
      <Host>
        <label class="label" htmlFor={this.controlId}>
          {this.label}
          {this.required ? <span class="required">{this.requiredText}</span> : null}
        </label>
        {this.hint ? (
          <p class="hint" id={`${this.controlId}${HINT_SUFFIX}`}>
            {this.hint}
          </p>
        ) : null}
        <div class="control">
          <slot />
        </div>
        {this.error ? (
          <p class="error" id={`${this.controlId}${ERROR_SUFFIX}`}>
            {this.error}
          </p>
        ) : null}
      </Host>
    );
  }

  /** The control's `aria-describedby` and `aria-invalid`. */
  private describe(): ControlDescription {
    const ids = [
      this.hint ? `${this.controlId}${HINT_SUFFIX}` : null,
      this.error ? `${this.controlId}${ERROR_SUFFIX}` : null,
    ];
    const describedBy = ids.filter((id) => id !== null).join(' ');
    return { describedBy: describedBy || null, invalid: Boolean(this.error) };
  }
}
