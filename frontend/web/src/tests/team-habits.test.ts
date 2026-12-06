// The team's shared habits: read-only cards, URL filters and the empty state (specs/003 US5), each
// with an axe check.
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/habits/team'), params: {} as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import TeamPage from '../routes/(app)/habits/team/+page.svelte';
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
import { pageOf, sessionResponse, stubRoutes } from './support';

describe('team habits page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    goto.mockReset();
    page.url = new URL('http://localhost/habits/team');
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows teammates habits as read-only cards with no link and no controls', async () => {
    stubRoutes([
      '/api/habits/team',
      () =>
        pageOf([{ id: 't1', name: 'Lunchtime walk', description: null, activityType: 'exercise', status: 'active' }]),
    ]);

    const { container } = render(TeamPage);

    await waitFor(() => expect(container.querySelector('tp-habit-card')).not.toBeNull());
    const card = container.querySelector('tp-habit-card')!;
    expect(card.getAttribute('href')).toBeNull();
    expect(card.getAttribute('heading')).toBe('Lunchtime walk');
    expect(screen.queryByRole('button', { name: 'Done' })).toBeNull();
    await expectNoSeriousViolations(container);
  });

  it('restores q, type and page from the URL and writes changes back', async () => {
    page.url = new URL('http://localhost/habits/team?q=run&type=exercise&page=2');
    const fetch = stubRoutes(['/api/habits/team', () => pageOf([], 0)]);
    render(TeamPage);
    await waitFor(() => expect(fetch).toHaveBeenCalled());
    expect(String(fetch.mock.calls[0]![0])).toBe('/api/habits/team?q=run&activityType=exercise&page=2&pageSize=20');

    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'sleep' } });

    await waitFor(() =>
      expect(goto).toHaveBeenCalledWith('/habits/team?q=run&type=sleep', { replace: true, reset: false }),
    );
  });

  it('explains when teammates share nothing', async () => {
    stubRoutes(['/api/habits/team', () => pageOf([], 0)]);

    const { container } = render(TeamPage);

    expect(await screen.findByText("Your teammates haven't shared any habits with the team yet.")).toBeTruthy();
    await expectNoSeriousViolations(container);
  });
});
