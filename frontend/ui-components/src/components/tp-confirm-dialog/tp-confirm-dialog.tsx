// tp-confirm-dialog (FR-014, FR-017): asks before an action, in a native modal <dialog>. Escape and
// a click on the backdrop cancel; focus starts on Cancel and returns to the opener on close.
import { Component, Event, Host, Prop, Watch, h, type EventEmitter, type VNode } from '@stencil/core';
import { CANCEL_KEY, DEFAULT_TONE, HEADING_ID_PREFIX } from './constants';
import { confirmDialogMessages } from './messages';
import type { DialogTone } from './types';

/** Numbers the headings, so each dialog's `aria-labelledby` is unique on the page. */
let headings = 0;

/** A modal question with confirm and cancel. */
@Component({
  tag: 'tp-confirm-dialog',
  styleUrl: 'tp-confirm-dialog.css',
  scoped: true,
})
export class TpConfirmDialog {
  /** The heading's id, fixed for the element's life. */
  private readonly headingId = `${HEADING_ID_PREFIX}${++headings}`;

  /** The native dialog. */
  private dialog?: HTMLDialogElement;

  /** The cancel button, focused on open. */
  private cancelButton?: HTMLButtonElement;

  /** What had focus when the dialog opened. */
  private opener: HTMLElement | null = null;

  /** Whether the dialog shows. The dialog sets it back to false when it closes. */
  @Prop({ mutable: true, reflect: true }) open = false;

  /** The question, rendered as the dialog's `h2`. */
  @Prop() heading!: string;

  /** What happens on confirm. */
  @Prop() message!: string;

  /** The confirm button's text, naming the action. */
  @Prop() confirmLabel: string = confirmDialogMessages.confirm;

  /** The cancel button's text. */
  @Prop() cancelLabel: string = confirmDialogMessages.cancel;

  /** `danger` styles the confirm button as destructive. */
  @Prop({ reflect: true }) tone: DialogTone = DEFAULT_TONE;

  /** The member confirmed. */
  @Event() tpConfirm!: EventEmitter<void>;

  /** The member cancelled, by the button, Escape or the backdrop. */
  @Event() tpCancel!: EventEmitter<void>;

  /** Shows or closes the native dialog when `open` changes. */
  @Watch('open')
  openChanged(open: boolean): void {
    if (open) {
      this.show();
    } else {
      this.hide();
    }
  }

  /** Shows the dialog when it starts open. */
  componentDidLoad(): void {
    if (this.open) {
      this.show();
    }
  }

  /** Renders the dialog. */
  render(): VNode {
    return (
      <Host>
        <dialog
          ref={(element) => (this.dialog = element)}
          aria-labelledby={this.headingId}
          onClick={(event: MouseEvent) => this.backdropClick(event)}
          onKeyDown={(event: KeyboardEvent) => this.keyDown(event)}
          onCancel={(event: Event) => this.nativeCancel(event)}
        >
          <div class="body">
            <h2 id={this.headingId}>{this.heading}</h2>
            <p class="message">{this.message}</p>
            <div class="actions">
              <tp-button>
                <button type="button" ref={(element) => (this.cancelButton = element)} onClick={() => this.cancel()}>
                  {this.cancelLabel}
                </button>
              </tp-button>
              <tp-button variant={this.tone === 'danger' ? 'danger' : 'primary'}>
                <button type="button" onClick={() => this.confirm()}>
                  {this.confirmLabel}
                </button>
              </tp-button>
            </div>
          </div>
        </dialog>
      </Host>
    );
  }

  /** Opens the dialog as a modal, or as an open dialog where `showModal` is missing. */
  private show(): void {
    const dialog = this.dialog;
    if (!dialog || dialog.hasAttribute('open')) {
      return;
    }
    this.opener = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    if (typeof dialog.showModal === 'function') {
      dialog.showModal();
    } else {
      dialog.setAttribute('open', '');
    }
    this.cancelButton?.focus();
  }

  /** Closes the dialog and returns focus to the opener. */
  private hide(): void {
    const dialog = this.dialog;
    if (!dialog || !dialog.hasAttribute('open')) {
      return;
    }
    if (typeof dialog.close === 'function') {
      dialog.close();
    } else {
      dialog.removeAttribute('open');
    }
    if (this.opener?.isConnected) {
      this.opener.focus();
    }
    this.opener = null;
  }

  /** Confirms and closes. */
  private confirm(): void {
    this.open = false;
    this.tpConfirm.emit();
  }

  /** Cancels and closes. */
  private cancel(): void {
    this.open = false;
    this.tpCancel.emit();
  }

  /** A click on the dialog itself, outside its body, is a click on the backdrop. */
  private backdropClick(event: MouseEvent): void {
    if (event.target === this.dialog) {
      this.cancel();
    }
  }

  /** Escape cancels through the same path as the button. */
  private keyDown(event: KeyboardEvent): void {
    if (event.key === CANCEL_KEY) {
      event.preventDefault();
      this.cancel();
    }
  }

  /** The browser's own close request (Escape or a back gesture) cancels too. */
  private nativeCancel(event: Event): void {
    event.preventDefault();
    this.cancel();
  }
}
