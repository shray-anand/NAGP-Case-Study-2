// @vitest-environment node
// The app's lint step (conventions rules 1 to 6, 9, 13 and 14; T074): ESLint's Node API with the
// app's own config on in-memory fixtures. Each fixture breaks one rule once; the last breaks none.
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ESLint } from 'eslint';
import { describe, expect, it } from 'vitest';
import { LINT_FIXTURES } from './constants.ts';

const webRoot = join(dirname(fileURLToPath(import.meta.url)), '..', '..');
const eslint = new ESLint({ cwd: webRoot, overrideConfigFile: join(webRoot, 'eslint.config.js') });

describe('the lint rules', () => {
  it.each(LINT_FIXTURES)('reports $name', async ({ filePath, code, ruleId }) => {
    const [result] = await eslint.lintText(code, { filePath: join(webRoot, filePath) });

    const errors = result!.messages.map((message) => message.ruleId ?? message.message);
    expect(errors).toEqual(ruleId === null ? [] : [ruleId]);
  });
});
