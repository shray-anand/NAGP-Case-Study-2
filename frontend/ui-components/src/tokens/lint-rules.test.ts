// The library's lint step in Stencil components (conventions rules 3, 5 and 15; T075): ESLint's Node
// API with the library's own config on in-memory `.tsx` fixtures, each breaking one rule once.
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ESLint } from 'eslint';
import { describe, expect, it } from 'vitest';
import { LINT_FIXTURES } from '../tests/constants';

const libraryRoot = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const eslint = new ESLint({ cwd: libraryRoot, overrideConfigFile: join(libraryRoot, 'eslint.config.js') });

describe('the lint rules in components', () => {
  it.each(LINT_FIXTURES)('reports $name', async ({ filePath, code, ruleId }) => {
    const [result] = await eslint.lintText(code, { filePath: join(libraryRoot, filePath) });

    const errors = result!.messages.map((message) => message.ruleId ?? message.message);
    expect(errors).toEqual(ruleId === null ? [] : [ruleId]);
  });
});
