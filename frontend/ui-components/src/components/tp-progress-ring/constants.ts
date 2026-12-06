// tp-progress-ring's range and SVG geometry (contracts/ui-components.md). The arc is drawn with a
// path length of 100, so its dash offset is the share left to go.
import type { ProgressRingSize } from './types';

/** The value's range. */
export const MIN_VALUE = 0;
export const MAX_VALUE = 100;

/** The ring's size unless set. */
export const DEFAULT_SIZE: ProgressRingSize = 'md';

/** The SVG's view box, centre and radius, in user units; the stroke width comes from a token. */
export const VIEW_BOX = '0 0 100 100';
export const CENTRE = 50;
export const RADIUS = 44;

/** The circles' normalised length, equal to the range. */
export const PATH_LENGTH = MAX_VALUE;

/** Starts the arc at twelve o'clock. */
export const ARC_ROTATION = 'rotate(-90 50 50)';
