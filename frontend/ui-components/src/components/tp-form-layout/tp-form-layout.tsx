// tp-form-layout (FR-014, FR-036 of specs/002-identity): stacks a form's fields, puts its actions
// last, and shows the form's message and field errors at the top, each linked to its field.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';
import { DEFAULT_COLUMNS } from './constants';
import { formLayoutMessages } from './messages';
import type { FormColumns, FormError } from './types';

/** A form's fields, their summary of errors and the actions. */
@Component({
  tag: 'tp-form-layout',
  styleUrl: 'tp-form-layout.css',
  scoped: true,
})
export class TpFormLayout {
  /** One or two columns of fields. */
  @Prop({ reflect: true }) columns: FormColumns = DEFAULT_COLUMNS;

  /** A form-level message, such as a failed sign-in. */
  @Prop() message: string | null = null;

  /** The fields' errors, each linked to its field. Set as a property. */
  @Prop() errors: readonly FormError[] = [];

  /** The summary's heading before the list of field errors. */
  @Prop() summaryTitle: string = formLayoutMessages.summaryTitle;

  /** Renders the summary, the fields and the actions. */
  render(): VNode {
    const errors = this.errors.filter((error) => error.messages.length > 0);
    return (
      <Host>
        {this.message || errors.length > 0 ? (
          <div class="summary" role="alert">
            {this.message ? <p class="message">{this.message}</p> : null}
            {errors.length > 0 ? <p class="title">{this.summaryTitle}</p> : null}
            {errors.length > 0 ? (
              <ul>
                {errors.map((error) => (
                  <li key={error.field}>
                    <a href={`#${error.field}`}>{`${error.label}: ${error.messages.join(' ')}`}</a>
                  </li>
                ))}
              </ul>
            ) : null}
          </div>
        ) : null}
        <div class="fields">
          <slot />
        </div>
        <div class="actions">
          <slot name="actions" />
        </div>
      </Host>
    );
  }
}
