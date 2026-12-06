// Conventions rule 13 (FR-026): every module in the library opens with a comment saying what it is
// for. Generated files (components.d.ts) are skipped.
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { filesWithoutHeader } from '../../../lint/file-headers.js';

const workspace = fileURLToPath(new URL('../..', import.meta.url));

describe('file headers (rule 13)', () => {
  it('finds a header comment on every library module', () => {
    expect(filesWithoutHeader(workspace)).toEqual([]);
  });
});
