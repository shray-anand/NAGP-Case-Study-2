// The dashboard's "Your account" card (US5, FR-026).
import { render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import Dashboard from '../routes/(app)/+page.svelte';
import { session } from '#lib/session.svelte.ts';
import { account, call, json, sessionResponse, stubFetch } from './support';

function card(): Record<string, string> {
  const dl = screen.getByRole('heading', { name: 'Your account' }).parentElement!.querySelector('dl')!;
  const terms = [...dl.querySelectorAll('dt')].map((d) => d.textContent ?? '');
  const values = [...dl.querySelectorAll('dd')].map((d) => d.textContent ?? '');
  return Object.fromEntries(terms.map((t, i) => [t, values[i]!]));
}

describe('dashboard', () => {
  beforeEach(() => {
    session.signOut();
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows the caller their own account from GET /me', async () => {
    session.signIn(sessionResponse());
    const fetch = stubFetch(json(account()));

    render(Dashboard);

    await waitFor(() => expect(screen.getByText('ana@example.test')).toBeTruthy());
    expect(call(fetch, 0).url).toBe('/api/identity/me');
    expect(card()).toEqual({
      'Display name': 'Ana Smith',
      'Email address': 'ana@example.test',
      Role: 'employee',
      Team: 'Platform Engineering',
    });
  });

  it('shows a manager the team they manage', async () => {
    session.signIn(sessionResponse({ role: 'manager', managed_team_id: 'team-fin' }));
    stubFetch(json(account({ role: 'manager', managedTeam: { id: 'team-fin', name: 'Finance' } })));

    render(Dashboard);

    await waitFor(() => expect(card()['Manages']).toBe('Finance'));
  });
});
