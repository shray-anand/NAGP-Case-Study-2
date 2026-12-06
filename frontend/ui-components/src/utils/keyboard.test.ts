// Roving tabindex: arrows, Home and End move between enabled items and stop at the ends.
import { describe, expect, it } from 'vitest';
import { ROVING_GROUP_SIZE as size } from '../tests/constants';
import { isRovingKey, nextIndex, tabIndexFor } from './keyboard';

const last = size - 1;
const allEnabled = (): boolean => true;
const skipSecond = (i: number): boolean => i !== 1;

describe('nextIndex', () => {
  it('moves one step with the arrows, forward with right and down, back with left and up', () => {
    expect(nextIndex('ArrowRight', 2, size, allEnabled)).toBe(2 + 1);
    expect(nextIndex('ArrowDown', 2, size, allEnabled)).toBe(2 + 1);
    expect(nextIndex('ArrowLeft', 2, size, allEnabled)).toBe(1);
    expect(nextIndex('ArrowUp', 2, size, allEnabled)).toBe(1);
  });

  it('stops at the ends instead of wrapping', () => {
    expect(nextIndex('ArrowRight', last, size)).toBeNull();
    expect(nextIndex('ArrowLeft', 0, size)).toBeNull();
  });

  it('goes to the first and last enabled item with Home and End', () => {
    expect(nextIndex('Home', last, size, (i) => i > 1)).toBe(2);
    expect(nextIndex('End', 0, size, (i) => i < last)).toBe(last - 1);
  });

  it('skips items that are not enabled', () => {
    expect(nextIndex('ArrowRight', 0, size, skipSecond)).toBe(2);
    expect(nextIndex('ArrowLeft', 2, size, skipSecond)).toBe(0);
  });

  it('ignores other keys and empty groups', () => {
    expect(nextIndex('Enter', 0, size)).toBeNull();
    expect(nextIndex('Home', 0, size, () => false)).toBeNull();
  });
});

describe('isRovingKey and tabIndexFor', () => {
  it('knows the six roving keys', () => {
    expect(['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown', 'Home', 'End'].every(isRovingKey)).toBe(true);
    expect(isRovingKey('Tab')).toBe(false);
  });

  it('puts only the active item in the tab order', () => {
    expect([0, 1, 2].map((i) => tabIndexFor(i, 1))).toEqual([-1, 0, -1]);
  });
});
