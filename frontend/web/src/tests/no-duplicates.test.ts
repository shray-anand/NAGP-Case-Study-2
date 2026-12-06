// @vitest-environment node
// One home for each shared piece (SC-005, FR-024, T076): the generic error and the mapping of an
// ApiProblem to text live in lib/core (and lib/api/http.ts, which builds the problems), and the
// area-state union in lib/core/types.ts. A copy anywhere else in lib/ or routes/ fails, and so does
// an app component that copies a library one (T081).
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { DUPLICATE_RULES, DUPLICATE_SCAN_ROOTS, LIBRARY_COMPONENT_COPY } from './constants.ts';
import type { DuplicateFinding, DuplicateRule } from './types.ts';

const src = fileURLToPath(new URL('..', import.meta.url));

/** Every .ts and .svelte file under `dir`, relative to src/, generated code left out. */
function sourceFiles(dir: string): string[] {
  return readdirSync(dir, { withFileTypes: true }).flatMap((entry) => {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) {
      return entry.name === 'generated' ? [] : sourceFiles(path);
    }
    return /\.(ts|svelte)$/.test(entry.name) ? [relative(src, path)] : [];
  });
}

/** The rules `content`, read from `file`, breaks. */
function findings(file: string, content: string, rules: readonly DuplicateRule[]): DuplicateFinding[] {
  return rules
    .filter((rule) => rule.pattern.test(content) && !rule.allowedIn.some((allowed) => file.startsWith(allowed)))
    .map((rule) => ({ rule: rule.name, file }));
}

describe('no duplicates (SC-005)', () => {
  it('finds each shared piece only in its home', () => {
    const files = DUPLICATE_SCAN_ROOTS.flatMap((root) => sourceFiles(join(src, root)));
    expect(files.length).toBeGreaterThan(0);

    const found = files.flatMap((file) => findings(file, readFileSync(join(src, file), 'utf8'), DUPLICATE_RULES));

    expect(found).toEqual([]);
  });

  it('detects a copy outside the home', () => {
    const copy = "type State = 'loading' | 'ready';\nconst text = problem.displayMessage ?? GENERIC_ERROR;\n";

    expect(findings('lib/habits/copy.ts', copy, DUPLICATE_RULES).map(({ rule }) => rule)).toEqual(
      DUPLICATE_RULES.map(({ name }) => name),
    );
    expect(findings('lib/core/types.ts', "type State = 'loading' | 'ready';", DUPLICATE_RULES)).toEqual([]);
  });

  it('keeps no app copy of a library component in lib/**/components/', () => {
    const components = sourceFiles(join(src, 'lib')).filter((file) => file.includes('/components/'));
    expect(components.length).toBeGreaterThan(0);

    expect(components.filter((file) => LIBRARY_COMPONENT_COPY.test(file))).toEqual([]);
    expect(LIBRARY_COMPONENT_COPY.test('lib/core/components/FormField.svelte')).toBe(true);
  });
});
