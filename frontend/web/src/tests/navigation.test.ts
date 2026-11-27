// The links per role (contracts/web-routes.md, US1-8).
import { describe, expect, it } from 'vitest';
import { linksFor } from '#lib/navigation.ts';

const labels = (role: Parameters<typeof linksFor>[0]) => linksFor(role).map((link) => link.label);

describe('navigation', () => {
  it('gives employees and managers only Home', () => {
    expect(labels('employee')).toEqual(['Home']);
    expect(labels('manager')).toEqual(['Home']);
  });

  it('gives administrators Home and Administration', () => {
    expect(linksFor('admin')).toEqual([
      { href: '/', label: 'Home' },
      { href: '/admin', label: 'Administration' },
    ]);
  });

  it('gives no links when signed out', () => {
    expect(linksFor(null)).toEqual([]);
  });
});
