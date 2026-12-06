// The values the library's build settings use (stencil.config.ts): the preview server's port and
// the font file copied from @fontsource-variable/schibsted-grotesk (FR-003, R5).

/** The preview page's port (`npm run start`), served on 127.0.0.1 only. */
export const DEV_SERVER_PORT = 3333;

/** The latin variable font file: weights 400 to 900, 46.7 KB (SC-007). */
export const FONT_FILE = 'schibsted-grotesk-latin-wght-normal.woff2';

/** Where the font file is, relative to src/. */
export const FONT_SOURCE = `../../../node_modules/@fontsource-variable/schibsted-grotesk/files/${FONT_FILE}`;

/** The components that render in light DOM (`scoped: true`, research R2). Their specs run in jsdom. */
export const SCOPED_COMPONENTS: readonly string[] = [
  'tp-button',
  'tp-form-field',
  'tp-form-layout',
  'tp-section',
  'tp-page-header',
  'tp-empty-state',
  'tp-confirm-dialog',
  'tp-week-ribbon',
];
