// The registration page (US3, FR-036), with axe checks of the form and its errors.
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto } = vi.hoisted(() => ({ goto: vi.fn() }));
vi.mock('$app/navigation', () => ({ goto }));

import Register from '../routes/(public)/register/+page.svelte';
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
import { account, call, json, problem, sessionResponse, stubFetch } from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';

const teamsPage = (page: number, total: number, ...names: string[]) =>
  json({ items: names.map((name) => ({ id: `id-${name}`, name })), page, pageSize: 100, total });

async function fill(teamId = 'id-Finance') {
  await waitFor(() => expect(screen.getByRole('option', { name: 'Finance' })).toBeTruthy());
  await fireEvent.input(await screen.findByLabelText(/^Email address/), { target: { value: 'eve@example.test' } });
  await fireEvent.input(await screen.findByLabelText(/^Display name/), { target: { value: 'Eve' } });
  await fireEvent.input(await screen.findByLabelText(/^Password/), { target: { value: 'correct horse battery' } });
  await fireEvent.change(await screen.findByLabelText(/^Team/), { target: { value: teamId } });
  await fireEvent.click(await screen.findByRole('button', { name: 'Register' }));
}

describe('registration page', () => {
  beforeEach(() => {
    session.signOut();
    goto.mockReset();
  });

  afterEach(() => vi.unstubAllGlobals());

  it('offers the teams from every page of GET /teams', async () => {
    const total = 3;
    const fetch = stubFetch(
      teamsPage(1, total, 'Administration', 'Finance'),
      teamsPage(2, total, 'Platform Engineering'),
    );

    const { container } = render(Register);

    await waitFor(() => expect(screen.getByRole('option', { name: 'Platform Engineering' })).toBeTruthy());
    expect(screen.getAllByRole('option').map((o) => o.textContent)).toEqual([
      'Choose a team',
      'Administration',
      'Finance',
      'Platform Engineering',
    ]);
    expect(call(fetch, 0).url).toBe('/api/identity/teams?page=1&pageSize=100');
    expect(call(fetch, 1).url).toBe('/api/identity/teams?page=2&pageSize=100');
    await expectNoSeriousViolations(container);
  });

  it('stores the session, loads the account and goes to / on success', async () => {
    const fetch = stubFetch(
      teamsPage(1, 1, 'Finance'),
      json(sessionResponse({ role: 'employee' }), HTTP_STATUS.created),
      json(account()),
    );
    render(Register);

    await fill();

    await waitFor(() => expect(goto).toHaveBeenCalledWith('/', { replace: true }));
    expect(JSON.parse(String(call(fetch, 1).init.body))).toEqual({
      email: 'eve@example.test',
      displayName: 'Eve',
      password: 'correct horse battery',
      teamId: 'id-Finance',
    });
    expect(session.role).toBe('employee');
    expect(session.displayName).toBe('Ana Smith');
  });

  it('shows each field error from a 400 under its field', async () => {
    stubFetch(
      teamsPage(1, 1, 'Finance'),
      problem(HTTP_STATUS.badRequest, {
        errors: { password: ['Use 12 to 128 characters.'], teamId: ['Choose a team.'] },
      }),
    );
    const { container } = render(Register);

    await fill();

    await waitFor(() =>
      expect(document.getElementById('password-error')?.textContent).toBe('Use 12 to 128 characters.'),
    );
    expect(document.getElementById('teamId-error')?.textContent).toBe('Choose a team.');
    expect(screen.getByRole('alert').textContent).toContain('Password: Use 12 to 128 characters.');
    expect(session.accessToken).toBeNull();
    await expectNoSeriousViolations(container);
  });

  it('shows the detail of a 409', async () => {
    stubFetch(
      teamsPage(1, 1, 'Finance'),
      problem(HTTP_STATUS.conflict, { detail: 'An account with this email address already exists.' }),
    );
    render(Register);

    await fill();

    await waitFor(() =>
      expect(screen.getByRole('alert').textContent).toContain('An account with this email address already exists.'),
    );
    expect(goto).not.toHaveBeenCalled();
  });
});
