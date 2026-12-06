// tp-section (FR-024): one independently loaded area of a page, with its heading and its loading,
// unavailable, empty and ready states, so a failed area never takes the rest of the page down.
import { Component, Event, Host, Prop, h, type EventEmitter, type VNode } from '@stencil/core';
import { DEFAULT_LEVEL, DEFAULT_STATE, HEADING_ID_PREFIX, NESTED_LEVEL } from './constants';
import { sectionMessages } from './messages';
import type { SectionLevel, SectionState } from './types';

/** Numbers the headings, so each section's `aria-labelledby` is unique on the page. */
let headings = 0;

/** A headed area of a page in one of four states. */
@Component({
  tag: 'tp-section',
  styleUrl: 'tp-section.css',
  scoped: true,
})
export class TpSection {
  /** The heading's id, fixed for the element's life. */
  private readonly headingId = `${HEADING_ID_PREFIX}${++headings}`;

  /** The section's heading. */
  @Prop() heading!: string;

  /** 2 for a page's section, 3 inside another section. */
  @Prop() level: SectionLevel = DEFAULT_LEVEL;

  /** Which content shows. */
  @Prop({ reflect: true }) state: SectionState = DEFAULT_STATE;

  /** Shown while loading. */
  @Prop() loadingText: string = sectionMessages.loading;

  /** Shown when the area could not load, such as the area's error message. */
  @Prop() unavailableText: string = sectionMessages.unavailable;

  /** Shows the retry button when unavailable. */
  @Prop() canRetry = false;

  /** The retry button's text. */
  @Prop() retryLabel: string = sectionMessages.retry;

  /** The member asked to load the area again. */
  @Event() tpRetry!: EventEmitter<void>;

  /** Renders the heading, the actions and the state's content. */
  render(): VNode {
    const Heading = this.level === NESTED_LEVEL ? 'h3' : 'h2';
    return (
      <Host>
        <section aria-labelledby={this.headingId} aria-busy={String(this.state === 'loading')}>
          <header class="header">
            <Heading class="heading" id={this.headingId}>
              {this.heading}
            </Heading>
            <div class="actions">
              <slot name="actions" />
            </div>
          </header>
          {this.content()}
        </section>
      </Host>
    );
  }

  /** The content for the current state. */
  private content(): VNode {
    switch (this.state) {
      case 'loading':
        return <p class="note">{this.loadingText}</p>;
      case 'unavailable':
        return (
          <div class="unavailable" role="status">
            <p class="note">{this.unavailableText}</p>
            {this.canRetry ? (
              <tp-button size="sm">
                <button type="button" onClick={() => this.tpRetry.emit()}>
                  {this.retryLabel}
                </button>
              </tp-button>
            ) : null}
          </div>
        );
      case 'empty':
        return (
          <div class="body">
            <slot name="empty" />
          </div>
        );
      default:
        return (
          <div class="body">
            <slot />
          </div>
        );
    }
  }
}
