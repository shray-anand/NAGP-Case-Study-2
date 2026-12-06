// tp-page-header (FR-002, FR-014): the page's one h1, an optional lead sentence and the page's
// actions, the same on every page.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';

/** A page's title block. */
@Component({
  tag: 'tp-page-header',
  styleUrl: 'tp-page-header.css',
  scoped: true,
})
export class TpPageHeader {
  /** The page's title, rendered as its `h1`. */
  @Prop() heading!: string;

  /** One sentence under the title; left out when empty. */
  @Prop() lead: string | null = null;

  /** Renders the title, the lead and the actions. */
  render(): VNode {
    return (
      <Host>
        <header class="header">
          <div class="titles">
            <h1>{this.heading}</h1>
            {this.lead ? <p class="lead">{this.lead}</p> : null}
          </div>
          <div class="actions">
            <slot name="actions" />
          </div>
        </header>
      </Host>
    );
  }
}
