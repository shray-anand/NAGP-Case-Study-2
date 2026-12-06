// The frontend lint rules shared by the app and the library (specs/009-ui-makeover-standards
// contracts/frontend-conventions.md, research R7). Every rule is an error (clarification 4).
import js from '@eslint/js';
import globals from 'globals';
import tseslint from 'typescript-eslint';
import {
  ALLOWED_NUMBERS,
  CONSTANT_FILES,
  GENERATED_FILES,
  MESSAGE_FILES,
  ROUTE_PAGES,
  SOURCE_FILE_MAX_LINES,
  ROUTE_PAGE_MAX_LINES,
  TEST_FILES,
  TOOLING_FILES,
  TYPE_FILES,
} from './lint/constants.js';
import { jsxOnly, namedConstants, svelteOnly, typeDeclarations } from './lint/selectors.js';

const sourceFiles = ['**/*.{js,mjs,ts,tsx,svelte}'];

/**
 * One `no-restricted-syntax` setting. Flat config replaces it per file, so each carries its full list.
 * @param {string[]} files
 * @param {{ selector: string, message: string }[]} selectors
 * @returns {import('eslint').Linter.Config}
 */
function restricted(files, selectors) {
  return { files, rules: { 'no-restricted-syntax': ['error', ...selectors] } };
}

/**
 * Raises every rule that a shared preset sets to `warn` to `error` (clarification 4).
 * @param {import('eslint').Linter.Config[]} configs
 * @returns {import('eslint').Linter.Config[]}
 */
export function allErrors(configs) {
  return configs.map((config) => {
    if (!config.rules) {
      return config;
    }
    const rules = /** @type {import('eslint').Linter.RulesRecord} */ (
      Object.fromEntries(
        Object.entries(config.rules).map(([name, setting]) => {
          const [severity, ...options] = Array.isArray(setting) ? setting : [setting];
          const raised = severity === 'warn' || severity === 1 ? 'error' : severity;
          return [name, options.length > 0 ? [raised, ...options] : raised];
        }),
      )
    );
    return { ...config, rules };
  });
}

/**
 * The shared configuration for one workspace.
 * @param {'web' | 'ui-components'} workspace
 * @returns {import('eslint').Linter.Config[]}
 */
export function baseConfig(workspace) {
  return [
    { ignores: GENERATED_FILES },
    {
      // No eslint-disable comments of any kind: a rule is followed or changed (clarification 4).
      linterOptions: { noInlineConfig: true, reportUnusedDisableDirectives: 'error' },
      languageOptions: { globals: { ...globals.browser } },
    },
    js.configs.recommended,
    ...tseslint.configs.recommended,
    {
      files: [...TOOLING_FILES, ...TEST_FILES],
      languageOptions: { globals: { ...globals.node, ...globals.browser } },
    },
    {
      files: sourceFiles,
      rules: {
        // Rules 1 and 2: short files.
        'max-lines': ['error', { max: SOURCE_FILE_MAX_LINES, skipBlankLines: false, skipComments: false }],
        // Rule 6: no magic numbers outside constants.ts.
        'no-magic-numbers': 'off',
        '@typescript-eslint/no-magic-numbers': [
          'error',
          { ignore: ALLOWED_NUMBERS, ignoreNumericLiteralTypes: true, ignoreEnums: true, ignoreTypeIndexes: true },
        ],
        // Rule 13: exported members have explicit types.
        '@typescript-eslint/explicit-module-boundary-types': 'error',
        // Rule 14: no Svelte stores.
        'no-restricted-imports': ['error', { paths: [{ name: 'svelte/store', message: 'Use runes (rule 14).' }] }],
      },
    },
    {
      files: ROUTE_PAGES,
      rules: { 'max-lines': ['error', { max: ROUTE_PAGE_MAX_LINES, skipBlankLines: false, skipComments: false }] },
    },
    { files: [...TEST_FILES, ...TOOLING_FILES], rules: { 'max-lines': 'off' } },
    { files: CONSTANT_FILES, rules: { '@typescript-eslint/no-magic-numbers': 'off' } },
    // Rules 3, 4, 5, 9, 14 and 15, most general first: each later entry carries its files' full list.
    restricted(sourceFiles, [...typeDeclarations, ...namedConstants]),
    restricted(['**/*.svelte'], [...typeDeclarations, ...namedConstants, ...svelteOnly]),
    restricted(['**/*.tsx'], [...typeDeclarations, ...namedConstants, ...jsxOnly]),
    restricted(TYPE_FILES, namedConstants),
    restricted([...CONSTANT_FILES, ...MESSAGE_FILES], typeDeclarations),
  ];
}
