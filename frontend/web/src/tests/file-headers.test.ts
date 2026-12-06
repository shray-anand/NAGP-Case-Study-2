// @vitest-environment node
// Conventions rule 13 (FR-026): every module in the app, and the shared lint files, opens with a
// comment saying what it is for. Generated files are skipped.
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { filesWithoutHeader, startsWithComment } from '../../../lint/file-headers.js';

const workspace = fileURLToPath(new URL('../..', import.meta.url));
const frontend = fileURLToPath(new URL('../../..', import.meta.url));

describe('file headers (rule 13)', () => {
  it('finds a header comment on every app module', () => {
    expect(filesWithoutHeader(workspace)).toEqual([]);
  });

  it('finds a header comment on the shared lint configuration', () => {
    const shared = filesWithoutHeader(frontend).filter(
      (file) => !file.startsWith('web') && !file.startsWith('ui-components'),
    );
    expect(shared).toEqual([]);
  });

  it('accepts line, block and Svelte comments and nothing else', () => {
    expect(startsWithComment('// The API client.\nexport {};')).toBe(true);
    expect(startsWithComment('\n/* Tokens */\n:root {}')).toBe(true);
    expect(startsWithComment('<!-- The shell. -->\n<script lang="ts"></script>')).toBe(true);
    expect(startsWithComment('export const x = 1;')).toBe(false);
    expect(startsWithComment('<script lang="ts">// late</script>')).toBe(false);
  });
});
