// tp-progress-ring (FR-013, contracts/ui-components.md): a circular progress indicator. The value is
// clamped to 0–100, the percentage is shown as text and the host exposes progressbar semantics.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';
import { ARC_ROTATION, CENTRE, DEFAULT_SIZE, MAX_VALUE, MIN_VALUE, PATH_LENGTH, RADIUS, VIEW_BOX } from './constants';
import { progressRingMessages as m } from './messages';
import type { ProgressRingSize } from './types';

/** A share of a goal, as a ring and a percentage. */
@Component({
  tag: 'tp-progress-ring',
  styleUrl: 'tp-progress-ring.css',
  shadow: true,
})
export class TpProgressRing {
  /** Progress from 0 to 100. Values outside the range are clamped; NaN counts as 0. */
  @Prop() value: number = MIN_VALUE;

  /** The accessible name, for example "Weekly goal". */
  @Prop() label!: string;

  /** Visual size only. Diameter and stroke come from the --tp-size-ring-* tokens. */
  @Prop({ reflect: true }) size: ProgressRingSize = DEFAULT_SIZE;

  /** Renders the track, the arc and the percentage. */
  render(): VNode {
    const value = this.clamped();
    const rounded = Math.round(value);
    return (
      <Host
        role="progressbar"
        aria-valuemin={String(MIN_VALUE)}
        aria-valuemax={String(MAX_VALUE)}
        aria-valuenow={String(rounded)}
        aria-label={this.label}
      >
        <div class="ring">
          <svg viewBox={VIEW_BOX} aria-hidden="true" focusable="false">
            <circle class="track" cx={CENTRE} cy={CENTRE} r={RADIUS} pathLength={PATH_LENGTH} />
            <circle
              class="arc"
              cx={CENTRE}
              cy={CENTRE}
              r={RADIUS}
              pathLength={PATH_LENGTH}
              stroke-dasharray={String(PATH_LENGTH)}
              stroke-dashoffset={String(PATH_LENGTH - value)}
              transform={ARC_ROTATION}
            />
          </svg>
          <span class="value">{m.percent(rounded)}</span>
        </div>
      </Host>
    );
  }

  /** The value within the range; NaN counts as the minimum. */
  private clamped(): number {
    const value = Number(this.value);
    return Number.isNaN(value) ? MIN_VALUE : Math.min(MAX_VALUE, Math.max(MIN_VALUE, value));
  }
}
