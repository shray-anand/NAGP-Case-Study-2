// tp-section's defaults (contracts/ui-components.md).
import type { SectionLevel, SectionState } from './types';

/** A page's own sections are level 2. */
export const DEFAULT_LEVEL: SectionLevel = 2;

/** The level of a section nested in another. */
export const NESTED_LEVEL: SectionLevel = 3;

/** Content shows unless the app says otherwise. */
export const DEFAULT_STATE: SectionState = 'ready';

/** The prefix of each section's heading id. */
export const HEADING_ID_PREFIX = 'tp-section-heading-';
