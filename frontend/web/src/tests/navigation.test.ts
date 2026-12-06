// The links per role (contracts/web-routes.md, US1-8; specs/003 contracts/web-routes.md, FR-028).
import { describe, expect, it } from 'vitest';
import { linksFor } from '#lib/navigation/links.ts';

const labels = (role: Parameters<typeof linksFor>[0]) => linksFor(role).map((link) => link.label);

describe('navigation', () => {
  it('gives employees Home, Habits, Challenges and Analytics', () => {
    expect(labels('employee')).toEqual(['Home', 'Habits', 'Challenges', 'Analytics']);
  });

  it('gives managers the team view after Analytics (specs/006 contracts/web-routes.md)', () => {
    expect(labels('manager')).toEqual(['Home', 'Habits', 'Challenges', 'Analytics', 'Team view']);
  });

  it('gives administrators every link, Administration last', () => {
    expect(linksFor('admin')).toEqual([
      { href: '/', label: 'Home' },
      { href: '/habits', label: 'Habits' },
      { href: '/challenges', label: 'Challenges' },
      { href: '/analytics', label: 'Analytics' },
      { href: '/manager', label: 'Team view' },
      { href: '/admin', label: 'Administration' },
    ]);
  });

  it('puts Analytics right after Challenges for every role (specs/006 contracts/web-routes.md)', () => {
    for (const role of ['employee', 'manager', 'admin'] as const) {
      const list = labels(role);
      expect(list.indexOf('Analytics')).toBe(list.indexOf('Challenges') + 1);
    }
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
