// Svelte template typings for the library's page building blocks (FR-014, research R13): the
// button, form, section, header, empty state, dialog and week ribbon. svelte-elements.d.ts
// references this file, so apps need only its one reference.
import type { HTMLAttributes } from 'svelte/elements';
import type { SectionLevel } from './components/tp-section/types';

declare module 'svelte/elements' {
  export interface SvelteHTMLElements {
    'tp-button': HTMLAttributes<HTMLElement> & {
      /** How much the slotted <button> or <a> stands out. Default "secondary". */
      variant?: 'primary' | 'secondary' | 'quiet' | 'danger';
      /** "sm" for actions inside a row. Default "md". */
      size?: 'md' | 'sm';
    };
    'tp-form-field': HTMLAttributes<HTMLElement> & {
      /** The visible label, rendered as <label for={controlId}>. */
      label: string;
      /** The slotted control's id. */
      'control-id'?: string;
      controlId?: string;
      /** Help under the label; sets the control's aria-describedby. */
      hint?: string | null;
      /** The field's error; sets aria-describedby and aria-invalid. */
      error?: string | null;
      /** Adds the visible "required" text. */
      required?: boolean;
      /** The required text. Default "required". */
      'required-text'?: string;
      requiredText?: string;
    };
    'tp-form-layout': HTMLAttributes<HTMLElement> & {
      /** One or two field columns; two collapse to one on narrow screens. */
      columns?: 1 | 2;
      /** The form-level message at the top, in the role="alert" summary. */
      message?: string | null;
      /** Each field's errors, linked to #field in the summary. Set as a property. */
      errors?: ReadonlyArray<{ field: string; label: string; messages: readonly string[] }>;
      /** The summary's heading. Default "Check the following:". */
      'summary-title'?: string;
      summaryTitle?: string;
    };
    'tp-section': HTMLAttributes<HTMLElement> & {
      /** The section's heading. */
      heading: string;
      /** 2 for a page's section, 3 inside another. Default 2. */
      level?: SectionLevel;
      /** Which content shows: the default slot when ready, the empty slot when empty. */
      state?: 'loading' | 'unavailable' | 'empty' | 'ready';
      /** Shown while loading. Default "Loading…". */
      'loading-text'?: string;
      loadingText?: string;
      /** Shown when unavailable, such as the area's message. Default "Temporarily unavailable". */
      'unavailable-text'?: string;
      unavailableText?: string;
      /** Shows the retry button when unavailable. */
      'can-retry'?: boolean;
      canRetry?: boolean;
      /** The retry button's text. Default "Retry". */
      'retry-label'?: string;
      retryLabel?: string;
      /** The member asked to load the area again. */
      ontpRetry?: (event: CustomEvent<void>) => void;
    };
    'tp-page-header': HTMLAttributes<HTMLElement> & {
      /** The page's title, rendered as its h1. */
      heading: string;
      /** One sentence under the title. */
      lead?: string | null;
    };
    'tp-empty-state': HTMLAttributes<HTMLElement> & {
      /** Why the area is empty. */
      message: string;
    };
    'tp-confirm-dialog': HTMLAttributes<HTMLElement> & {
      /** Whether the modal shows; the dialog sets it back to false when it closes. */
      open?: boolean;
      /** The question, rendered as the dialog's h2. */
      heading: string;
      /** What happens on confirm. */
      message: string;
      /** The confirm button's text. Default "Confirm". */
      'confirm-label'?: string;
      confirmLabel?: string;
      /** The cancel button's text. Default "Cancel". */
      'cancel-label'?: string;
      cancelLabel?: string;
      /** "danger" styles the confirm button as destructive. */
      tone?: 'default' | 'danger';
      /** The member confirmed. */
      ontpConfirm?: (event: CustomEvent<void>) => void;
      /** The member cancelled, by the button, Escape or the backdrop. */
      ontpCancel?: (event: CustomEvent<void>) => void;
    };
    'tp-week-ribbon': HTMLAttributes<HTMLElement> & {
      /** Seven days, oldest first, today last. Set as a property. */
      days?: Array<{
        date: string;
        status: 'done' | 'missed' | 'unlogged';
        selectable: boolean;
        band: 'none' | 'start' | 'middle' | 'end';
        isToday: boolean;
      }>;
      /** YYYY-MM-DD: the day Done and Missed log. Default today. */
      'selected-day'?: string | null;
      selectedDay?: string | null;
      /** The day being logged: disables the action row. */
      'pending-day'?: string | null;
      pendingDay?: string | null;
      /** The last log's outcome, shown in an alert. */
      message?: string | null;
      /** Shows Retry with the message. */
      'can-retry'?: boolean;
      canRetry?: boolean;
      /** Every day shown, none logged: an archived habit. */
      'read-only'?: boolean;
      readOnly?: boolean;
      /** The group's name, such as the habit's name. */
      label: string;
      /** Defaults "Done", "Missed", "Retry", "Today" and "Not available". */
      'done-label'?: string;
      doneLabel?: string;
      'missed-label'?: string;
      missedLabel?: string;
      'retry-label'?: string;
      retryLabel?: string;
      'today-label'?: string;
      todayLabel?: string;
      'unavailable-label'?: string;
      unavailableLabel?: string;
      /** Each status's words in a day's announcement. Set as a property. */
      statusLabels?: Readonly<Record<'done' | 'missed' | 'unlogged', string>>;
      /** The member logged the selected day. */
      ontpLog?: (event: CustomEvent<{ day: string; status: 'done' | 'missed' }>) => void;
      /** The member asked to repeat the last log. */
      ontpRetry?: (event: CustomEvent<void>) => void;
      /** The member selected a day. */
      ontpSelectDay?: (event: CustomEvent<{ day: string }>) => void;
    };
  }
}
