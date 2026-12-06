// The week ribbon's day marks (R3, FR-010): done a filled disc with a check, missed a ring with a
// slash, not logged a dashed ring, not available a small dot. Shapes differ, so colour is never the
// only cue; the styles are in tp-week-ribbon.css.
import { h, type FunctionalComponent } from '@stencil/core';
import { CHECK_PATH, DISC_RADIUS, DOT_RADIUS, MARK_CENTRE, MARK_VIEW_BOX, RING_RADIUS, SLASH_PATH } from './constants';
import type { MarkProps, RibbonMark } from './types';

/** The circle's radius for each mark. */
function radius(mark: RibbonMark): string {
  if (mark === 'done') {
    return DISC_RADIUS;
  }
  return mark === 'unavailable' ? DOT_RADIUS : RING_RADIUS;
}

/** One day's mark, hidden from assistive technology: the day's name says its status. */
export const Mark: FunctionalComponent<MarkProps> = ({ mark }) => (
  <svg class={`mark mark-${mark}`} viewBox={MARK_VIEW_BOX} aria-hidden="true" focusable="false">
    <circle cx={MARK_CENTRE} cy={MARK_CENTRE} r={radius(mark)} />
    {mark === 'done' ? <path d={CHECK_PATH} /> : null}
    {mark === 'missed' ? <path d={SLASH_PATH} /> : null}
  </svg>
);
