// The app's lint rules: the shared frontend base plus Svelte parsing and the Svelte plugin's checks
// (specs/009-ui-makeover-standards research R7).
import svelte from 'eslint-plugin-svelte';
import svelteParser from 'svelte-eslint-parser';
import tseslint from 'typescript-eslint';
import { allErrors, baseConfig } from '../eslint.base.js';

export default allErrors([
  ...baseConfig('web'),
  ...svelte.configs['flat/recommended'],
  {
    // After the TypeScript preset, which sets its parser for every file.
    files: ['**/*.svelte', '**/*.svelte.ts'],
    languageOptions: {
      parser: svelteParser,
      parserOptions: { parser: tseslint.parser, extraFileExtensions: ['.svelte'] },
    },
  },
  {
    files: ['**/*.svelte'],
    rules: {
      'svelte/valid-compile': 'error',
      'svelte/no-reactive-reassign': 'error',
    },
  },
  {
    // The app is served from the origin's root with no base path, so resolve() would change nothing.
    rules: { 'svelte/no-navigation-without-resolve': 'off' },
  },
]);
