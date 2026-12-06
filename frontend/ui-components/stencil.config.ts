// The library's build: the custom elements the app consumes, the preview page, and the copied
// tokens, foundation and font files (FR-001, FR-003).
import type { Config } from '@stencil/core';
import { DEV_SERVER_PORT, FONT_FILE, FONT_SOURCE } from './constants.ts';

export const config: Config = {
  namespace: 'teampulse',
  outputTargets: [
    {
      // What the app consumes: one defineCustomElements() plus one module per component (research R13).
      type: 'dist-custom-elements',
      dir: 'dist/components',
      customElementsExportBehavior: 'bundle',
      externalRuntime: false,
      generateTypeDeclarations: true,
      copy: [
        { src: 'tokens/tokens.css', dest: 'dist/tokens.css', warn: true },
        { src: 'tokens/foundation.css', dest: 'dist/foundation.css', warn: true },
        // The one typeface, served from the app's own origin (FR-003, SC-007, R5).
        { src: FONT_SOURCE, dest: `dist/fonts/${FONT_FILE}`, warn: true },
      ],
    },
    {
      // The preview page (npm run start), served on 127.0.0.1:3333 only (FR-006).
      type: 'www',
      serviceWorker: null,
      copy: [
        { src: 'tokens/tokens.css', dest: 'tokens.css', warn: true },
        { src: 'tokens/foundation.css', dest: 'foundation.css', warn: true },
        { src: FONT_SOURCE, dest: `fonts/${FONT_FILE}`, warn: true },
      ],
    },
  ],
  extras: {
    // Lets Svelte update the slotted children of scoped components (research R2).
    experimentalSlotFixes: true,
  },
  devServer: {
    address: '127.0.0.1',
    port: DEV_SERVER_PORT,
    openBrowser: false,
  },
};
