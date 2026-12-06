// tp-section's types (contracts/ui-components.md, data-model.md section 2).

/** One area's state, as the app's `Area` reports it. */
export type SectionState = 'loading' | 'unavailable' | 'empty' | 'ready';

/** The heading level: 2 for a page's sections, 3 for a section inside one. */
export type SectionLevel = 2 | 3;
