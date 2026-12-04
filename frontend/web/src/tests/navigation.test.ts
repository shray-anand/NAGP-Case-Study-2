// The links per role (contracts/web-routes.md, US1-8; specs/003 contracts/web-routes.md, FR-028).
import { describe, expect, it } from 'vitest';
import { linksFor } from '#lib/navigation.ts';

const labels = (role: Parameters<typeof linksFor>[0]) => linksFor(role).map((link) => link.label);

describe('navigation', () => {
  it('gives employees and managers Home, Habits and Challenges', () => {
    expect(labels('employee')).toEqual(['Home', 'Habits', 'Challenges']);
    expect(labels('manager')).toEqual(['Home', 'Habits', 'Challenges']);
  });

  it('gives administrators Home, Habits, Challenges and Administration', () => {
    expect(linksFor('admin')).toEqual([
      { href: '/', label: 'Home' },
      { href: '/habits', label: 'Habits' },
      { href: '/challenges', label: 'Challenges' },
      { href: '/admin', label: 'Administration' },
    ]);
  });

  it('puts Challenges right after Habits for every role (specs/005 contracts/web-routes.md)', () => {
    for (const role of ['employee', 'manager', 'admin'] as const) {
      const list = labels(role);
      expect(list.indexOf('Challenges')).toBe(list.indexOf('Habits') + 1);
    }
  });

  it('gives no links when signed out', () => {
    expect(linksFor(null)).toEqual([]);
  });
});
