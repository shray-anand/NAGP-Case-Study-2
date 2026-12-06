// The team administration page and the admin guard (US2), with axe checks of the list and the form's errors.
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { isRedirect } from '@sveltejs/kit';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto } = vi.hoisted(() => ({ goto: vi.fn() }));
vi.mock('$app/navigation', () => ({ goto }));

import AdminTeams from '../routes/(app)/admin/teams/+page.svelte';
import { load as adminGuard } from '../routes/(app)/admin/+layout';
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
import { call, json, problem, sessionResponse, stubFetch } from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';

const team = (name: string, memberCount = 0) => ({
  id: `id-${name}`,
  name,
  memberCount,
  createdAt: '2026-11-26T10:00:00Z',
});
const pageOf = (...items: ReturnType<typeof team>[]) => ({ items, page: 1, pageSize: 20, total: items.length });

describe('admin teams page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse({ role: 'admin' }));
  });

  afterEach(() => vi.unstubAllGlobals());

  it('lists teams with their member counts', async () => {
    stubFetch(json(pageOf(team('Administration', 1), team('Finance'))));

    const { container } = render(AdminTeams);

    await waitFor(() => expect(screen.getByRole('cell', { name: 'Administration' })).toBeTruthy());
    const rows = screen
      .getAllByRole('row')
      .slice(1)
      .map((r) => [...r.querySelectorAll('td')].slice(0, 2).map((c) => c.textContent));
    expect(rows).toEqual([
      ['Administration', '1'],
      ['Finance', '0'],
    ]);
    await expectNoSeriousViolations(container);
  });

  it('creates a team and shows it in the list', async () => {
    const fetch = stubFetch(
      json(pageOf(team('Administration', 1))),
      json(team('Platform Engineering'), HTTP_STATUS.created),
      json(pageOf(team('Administration', 1), team('Platform Engineering'))),
    );
    render(AdminTeams);
    await waitFor(() => expect(screen.getByRole('cell', { name: 'Administration' })).toBeTruthy());

    await fireEvent.input(await screen.findByLabelText(/^Team name/), { target: { value: 'Platform Engineering' } });
    await fireEvent.click(await screen.findByRole('button', { name: 'Create team' }));

    await waitFor(() => expect(screen.getByRole('cell', { name: 'Platform Engineering' })).toBeTruthy());
    expect(call(fetch, 1).init.method).toBe('POST');
    expect(JSON.parse(String(call(fetch, 1).init.body))).toEqual({ name: 'Platform Engineering' });
    expect(screen.getByRole('status').textContent).toContain('Platform Engineering');
  });

  it('shows a 409 detail under the name field', async () => {
    stubFetch(
      json(pageOf(team('Finance'))),
      problem(HTTP_STATUS.conflict, { detail: 'A team with this name already exists.' }),
    );
    render(AdminTeams);
    await waitFor(() => expect(screen.getByRole('cell', { name: 'Finance' })).toBeTruthy());

    await fireEvent.input(await screen.findByLabelText(/^Team name/), { target: { value: ' finance ' } });
    await fireEvent.click(await screen.findByRole('button', { name: 'Create team' }));

    await waitFor(() =>
      expect(document.getElementById('name-error')?.textContent).toBe('A team with this name already exists.'),
    );
  });

  it('shows field errors from a 400 under the name field', async () => {
    stubFetch(json(pageOf()), problem(HTTP_STATUS.badRequest, { errors: { name: ['Use 1 to 60 characters.'] } }));
    const { container } = render(AdminTeams);

    await fireEvent.click(await screen.findByRole('button', { name: 'Create team' }));

    await waitFor(() => expect(document.getElementById('name-error')?.textContent).toBe('Use 1 to 60 characters.'));
    await expectNoSeriousViolations(container);
  });
});

describe('admin guard', () => {
  const event = { parent: async () => ({}) } as never;

  async function redirectOf(): Promise<string | null> {
    try {
      await adminGuard(event);
      return null;
    } catch (error) {
      if (isRedirect(error)) {
        return error.location;
      }
      throw error;
    }
  }

  it.each(['employee', 'manager'])('sends a %s to the dashboard', async (role) => {
    session.signOut();
    session.signIn(sessionResponse({ role }));

    expect(await redirectOf()).toBe('/');
  });

  it('lets an administrator in', async () => {
    session.signOut();
    session.signIn(sessionResponse({ role: 'admin' }));

    expect(await redirectOf()).toBeNull();
  });
});
