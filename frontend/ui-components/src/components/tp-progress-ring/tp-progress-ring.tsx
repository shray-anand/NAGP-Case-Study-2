import { Component, Host, Prop, h } from '@stencil/core';

export type ProgressRingSize = 'sm' | 'md' | 'lg';

/**
 * A circular progress indicator (contracts/ui-components.md). The value is clamped to 0–100,
 * the percentage is shown as text, and the host exposes progressbar semantics.
 */
@Component({
  tag: 'tp-progress-ring',
  styleUrl: 'tp-progress-ring.css',
  shadow: true,
})
export class TpProgressRing {
  /** Progress from 0 to 100. Values outside the range are clamped; NaN counts as 0. */
  @Prop() value: number = 0;

  /** The accessible name, for example "Weekly goal". */
  @Prop() label!: string;

  /** Visual size only. Diameter and stroke come from the --tp-size-ring-* tokens. */
  @Prop({ reflect: true }) size: ProgressRingSize = 'md';

  private clamped(): number {
    const value = Number(this.value);
    if (Number.isNaN(value)) {
      return 0;
    }
    return Math.min(100, Math.max(0, value));
  }

  render() {
    const value = this.clamped();
    const rounded = Math.round(value);

    return (
      <Host
        role="progressbar"
        aria-valuemin="0"
        aria-valuemax="100"
        aria-valuenow={String(rounded)}
        aria-label={this.label}
      >
        <div class="ring">
          <svg viewBox="0 0 100 100" aria-hidden="true" focusable="false">
            <circle class="track" cx="50" cy="50" r="44" pathLength={100} />
            <circle
              class="arc"
              cx="50"
              cy="50"
              r="44"
              pathLength={100}
              stroke-dasharray="100"
              stroke-dashoffset={String(100 - value)}
              transform="rotate(-90 50 50)"
            />
          </svg>
          <span class="value">{rounded}%</span>
        </div>
      </Host>
    );
  }
}
