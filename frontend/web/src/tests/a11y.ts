// One axe-core check per rendered page (SC-002, research R11). jsdom can't measure colour contrast,
// so that rule is off here; the library's contrast test covers the token pairs instead.
import axe from 'axe-core';
import { expect } from 'vitest';
import { A11Y_DISABLED_RULES, A11Y_FAILING_IMPACTS } from './constants.ts';

/** Fails the test when axe-core finds a serious or critical issue in `container`. */
export async function expectNoSeriousViolations(container: Element = document.body): Promise<void> {
  const results = await axe.run(container, {
    rules: Object.fromEntries(A11Y_DISABLED_RULES.map((rule) => [rule, { enabled: false }])),
  });
  const failing = results.violations.filter((violation) => A11Y_FAILING_IMPACTS.includes(violation.impact ?? ''));
  expect(failing.map((violation) => `${violation.id}: ${violation.help}`)).toEqual([]);
}
