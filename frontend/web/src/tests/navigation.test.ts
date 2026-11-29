// The links per role (contracts/web-routes.md, US1-8; specs/003 contracts/web-routes.md, FR-028).
import { describe, expect, it } from 'vitest';
import { linksFor } from '#lib/navigation.ts';

const labels = (role: Parameters<typeof linksFor>[0]) => linksFor(role).map((link) => link.label);

describe('navigation', () => {
  it('gives employees and managers Home and Habits', () => {
    expect(labels('employee')).toEqual(['Home', 'Habits']);
    expect(labels('manager')).toEqual(['Home', 'Habits']);
  });

  it('gives administrators Home, Habits and Administration', () => {
    expect(linksFor('admin')).toEqual([
      { href: '/', label: 'Home' },
      { href: '/habits', label: 'Habits' },
      { href: '/admin', label: 'Administration' },
    ]);
  });

  it('gives no links when signed out', () => {
    expect(linksFor(null)).toEqual([]);
  });
});
