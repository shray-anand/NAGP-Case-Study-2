// The open-redirect guard for ?returnTo= (contracts/web-routes.md).
import { describe, expect, it } from 'vitest';
import { safeReturnTo, signInUrl } from '#lib/core/return-to.ts';

describe('safeReturnTo', () => {
  it.each(['/', '/x?y=1', '/admin/users?role=manager&page=2', '/a/b#c'])('accepts the same-origin path %s', (path) => {
    expect(safeReturnTo(path)).toBe(path);
  });

  it.each([
    null,
    undefined,
    '',
    '//evil',
    '//evil.example/path',
    '/\\evil',
    '/x\\y',
    'https://evil',
    'javascript:alert(1)',
    'evil',
    '/\t/evil',
  ])('falls back to / for %s', (value) => {
    expect(safeReturnTo(value)).toBe('/');
  });
});

describe('signInUrl', () => {
  it('carries the path and query', () => {
    expect(signInUrl(new URL('http://localhost/admin/users?role=manager'))).toBe(
      '/signin?returnTo=%2Fadmin%2Fusers%3Frole%3Dmanager',
    );
  });
});
