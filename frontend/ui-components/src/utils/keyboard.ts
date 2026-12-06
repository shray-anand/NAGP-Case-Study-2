// Roving tabindex (WAI-ARIA Authoring Practices): one item of a group is in the tab order, and the
// arrow keys, Home and End move between items. Used by tp-week-ribbon (FR-017, User Story 1).
import { FIRST_KEY, LAST_KEY, NEXT_KEYS, NOT_A_TAB_STOP, PREVIOUS_KEYS, TAB_STOP } from './constants';
import type { RovingKey } from './types';

/** Whether `key` moves focus in a roving group. */
export function isRovingKey(key: string): key is RovingKey {
  return (
    (PREVIOUS_KEYS as readonly string[]).includes(key) ||
    (NEXT_KEYS as readonly string[]).includes(key) ||
    key === FIRST_KEY ||
    key === LAST_KEY
  );
}

/**
 * The index `key` moves to from `current` in a group of `count` items, skipping items `isEnabled`
 * rejects; arrows stop at the ends instead of wrapping. Null when the key doesn't move focus or no
 * enabled item lies that way.
 */
export function nextIndex(
  key: string,
  current: number,
  count: number,
  isEnabled: (index: number) => boolean = () => true,
): number | null {
  if (!isRovingKey(key)) {
    return null;
  }
  const indices = Array.from({ length: count }, (_, i) => i).filter(isEnabled);
  if (indices.length === 0) {
    return null;
  }
  if (key === FIRST_KEY) {
    return indices[0]!;
  }
  if (key === LAST_KEY) {
    return indices[indices.length - 1]!;
  }
  const forward = NEXT_KEYS.includes(key);
  const candidates = forward ? indices.filter((i) => i > current) : indices.filter((i) => i < current).reverse();
  return candidates[0] ?? null;
}

/** The tabindex of item `index` when `active` is the group's tab stop. */
export function tabIndexFor(index: number, active: number): number {
  return index === active ? TAB_STOP : NOT_A_TAB_STOP;
}
