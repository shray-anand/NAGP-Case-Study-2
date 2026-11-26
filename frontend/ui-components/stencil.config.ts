import type { Config } from '@stencil/core';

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
      copy: [{ src: 'tokens/tokens.css', dest: 'dist/tokens.css', warn: true }],
    },
    {
      // The preview page (npm run start), served on 127.0.0.1:3333 only (FR-006).
      type: 'www',
      serviceWorker: null,
      copy: [{ src: 'tokens/tokens.css', dest: 'tokens.css', warn: true }],
    },
  ],
  devServer: {
    address: '127.0.0.1',
    port: 3333,
    openBrowser: false,
  },
};
