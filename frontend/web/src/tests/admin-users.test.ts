// The user administration page (US4, FR-024): URL-driven filters, role controls and problems.
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/admin/users') },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import AdminUsers from '../routes/(app)/admin/users/+page.svelte';
import { session } from '#lib/session.svelte.ts';
import { json, problem, sessionResponse } from './support';

const teams = json({
  items: [
    { id: 'team-fin', name: 'Finance' },
    { id: 'team-pe', name: 'Platform Engineering' },
  ],
  page: 1,
  pageSize: 100,
  total: 2,
});

const user = (overrides: Record<string, unknown> = {}) => ({
  id: 'user-eve',
  email: 'eve@example.test',
  displayName: 'Eve',
  role: 'employee',
  team: { id: 'team-pe', name: 'Platform Engineering' },
  managedTeam: null,
  status: 'active',
  createdAt: '2026-11-26T10:00:00Z',
  ...overrides,
});
const usersPage = (...items: ReturnType<typeof user>[]) => json({ items, page: 1, pageSize: 20, total: items.length });

// The page loads teams and users at the same time, so answer by URL rather than by order.
function stubByUrl(users: () => Response, ...writes: Response[]) {
  const queue = [...writes];
  const mock = vi.fn(async (input: RequestInfo | URL, _init?: RequestInit) => {
    const url = String(input);
    if (url.startsWith('/api/identity/teams')) {
      return teams.clone();
    }
    if (url.startsWith('/api/identity/admin/users?') || url === '/api/identity/admin/users') {
      return users();
    }
    const next = queue.shift();
    if (!next) {
      throw new Error(`Unexpected request ${url}`);
    }
    return next;
  });
  vi.stubGlobal('fetch', mock);
  return mock;
}

describe('admin users page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse({ role: 'admin' }));
    goto.mockReset();
    page.url = new URL('http://localhost/admin/users');
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows the next-sign-in note', async () => {
    stubByUrl(() => usersPage(user()));

    render(AdminUsers);

    expect(screen.getByText(/apply at the user's next sign-in, within 60 minutes/)).toBeTruthy();
  });

  it('restores the filters from the URL query and sends them to the API', async () => {
    page.url = new URL('http://localhost/admin/users?role=manager&status=active&teamId=team-fin');
    const fetch = stubByUrl(() => usersPage());

    render(AdminUsers);

    await waitFor(() => expect(screen.getByText('No accounts match these filters.')).toBeTruthy());
    const usersCall = fetch.mock.calls.map(([input]) => String(input)).find((u) => u.startsWith('/api/identity/admin/users'));
    expect(usersCall).toBe('/api/identity/admin/users?teamId=team-fin&role=manager&status=active&page=1&pageSize=20');
    expect((screen.getByLabelText('Role') as HTMLSelectElement).value).toBe('manager');
    expect((screen.getByLabelText('Status') as HTMLSelectElement).value).toBe('active');
  });

  it('puts a changed filter in the URL query', async () => {
    stubByUrl(() => usersPage(user()));
    render(AdminUsers);
    await waitFor(() => expect(screen.getByRole('cell', { name: 'Eve' })).toBeTruthy());

    await fireEvent.change(screen.getByLabelText('Role'), { target: { value: 'manager' } });

    expect(goto).toHaveBeenCalledWith('/admin/users?role=manager', { replace: true, reset: false });
  });

  it('shows the managed-team choice when manager is chosen, and saves it', async () => {
    const fetch = stubByUrl(
      () => usersPage(user()),
      json(user({ role: 'manager', managedTeam: { id: 'team-fin', name: 'Finance' } })),
    );
    render(AdminUsers);
    await waitFor(() => expect(screen.getByRole('cell', { name: 'Eve' })).toBeTruthy());
    expect(screen.queryByLabelText('Team Eve manages')).toBeNull();

    await fireEvent.change(screen.getByLabelText('Role for Eve'), { target: { value: 'manager' } });
    const managed = await screen.findByLabelText('Team Eve manages');
    await waitFor(() => expect(screen.getAllByRole('option', { name: 'Finance' }).length).toBeGreaterThan(1));
    await fireEvent.change(managed, { target: { value: 'team-fin' } });
    await fireEvent.click(screen.getByRole('button', { name: 'Save role' }));

    await waitFor(() => expect(screen.getByRole('status').textContent).toContain('next sign-in'));
    const put = fetch.mock.calls.find(([input]) => String(input).endsWith('/role'))! as unknown as [string, RequestInit];
    expect(JSON.parse(String(put[1].body))).toEqual({ role: 'manager', managedTeamId: 'team-fin' });
    expect(screen.getByText('Manages Finance')).toBeTruthy();
  });

  it('shows the detail of a 409', async () => {
    stubByUrl(
      () => usersPage(user({ role: 'admin' })),
      problem(409, { detail: 'The platform must keep at least one active administrator.' }),
    );
    render(AdminUsers);
    await waitFor(() => expect(screen.getByRole('cell', { name: 'Eve' })).toBeTruthy());

    await fireEvent.click(screen.getByRole('button', { name: 'Deactivate' }));

    await waitFor(() =>
      expect(screen.getByRole('alert').textContent).toBe('The platform must keep at least one active administrator.'),
    );
  });

  it('shows the field message of a 400', async () => {
    stubByUrl(() => usersPage(user()), problem(400, { errors: { managedTeamId: ['Choose the team this manager views.'] } }));
    render(AdminUsers);
    await waitFor(() => expect(screen.getByRole('cell', { name: 'Eve' })).toBeTruthy());

    await fireEvent.change(screen.getByLabelText('Role for Eve'), { target: { value: 'manager' } });
    await fireEvent.click(screen.getByRole('button', { name: 'Save role' }));

    await waitFor(() => expect(screen.getByRole('alert').textContent).toBe('Choose the team this manager views.'));
  });
});
