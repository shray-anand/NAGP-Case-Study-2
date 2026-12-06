// The library's lint rules: the shared frontend base, with Stencil's JSX factory `h`
// (specs/009-ui-makeover-standards research R7).
import { allErrors, baseConfig } from '../eslint.base.js';

export default allErrors([
  ...baseConfig('ui-components'),
  {
    files: ['**/*.tsx'],
    languageOptions: { parserOptions: { jsxPragma: 'h', jsxFragmentName: 'Fragment' } },
  },
]);
