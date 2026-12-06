// The badge collection page (specs/005-challenges-leaderboards-badges US4, FR-024,
// contracts/web-routes.md "States on each page"), with axe checks of the ready and unavailable states.
import { render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import BadgesPage from '../routes/(app)/challenges/badges/+page.svelte';
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
import { deferred, json, problem, sessionResponse, stubRoutes } from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';

const catalog = [
  {
    badgeId: 'first-step',
    name: 'First step',
    description: 'Mark any habit as done for the first time.',
    earnedOn: '2026-12-01',
  },
  {
    badgeId: 'one-week-strong',
    name: 'One week strong',
    description: 'Keep a habit going for 7 days in a row.',
    earnedOn: null,
  },
  {
    badgeId: 'thirty-day-habit',
    name: 'Thirty-day habit',
    description: 'Keep a habit going for 30 days in a row.',
    earnedOn: null,
  },
  {
    badgeId: 'goal-achieved',
    name: 'Goal achieved',
    description: 'Mark one of your habits as completed.',
    earnedOn: '2026-12-02',
  },
  {
    badgeId: 'challenge-finisher',
    name: 'Challenge finisher',
    description: 'Reach the target in a challenge you joined.',
    earnedOn: null,
  },
];

const shown = (container: HTMLElement) =>
  [...container.querySelectorAll('tp-badge')].map((el) => [el.getAttribute('name'), el.getAttribute('earned-on')]);

describe('badges page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows every badge, earned first, each group in catalog order', async () => {
    const fetch = stubRoutes(['/api/challenges/badges', () => json({ badges: catalog })]);

    const { container } = render(BadgesPage);

    await waitFor(() => expect(shown(container).length).toBe(catalog.length));
    expect(shown(container)).toEqual([
      ['First step', '2026-12-01'],
      ['Goal achieved', '2026-12-02'],
      ['One week strong', null],
      ['Thirty-day habit', null],
      ['Challenge finisher', null],
    ]);
    expect(container.querySelector('tp-badge')!.getAttribute('description')).toBe(
      'Mark any habit as done for the first time.',
    );
    expect(screen.getByText(/You have earned 2 of 5 badges/)).toBeTruthy();
    expect(fetch.mock.calls.map(([url]) => String(url))).toEqual(['/api/challenges/badges']);
    await expectNoSeriousViolations(container);
  });

  it('shows the whole catalog to a new member, none earned', async () => {
    stubRoutes(['/api/challenges/badges', () => json({ badges: catalog.map((b) => ({ ...b, earnedOn: null })) })]);

    const { container } = render(BadgesPage);

    await waitFor(() => expect(shown(container).length).toBe(catalog.length));
    expect(shown(container).map(([name]) => name)).toEqual(catalog.map((b) => b.name));
    expect(shown(container).every(([, earnedOn]) => earnedOn === null)).toBe(true);
  });

  it('shows "Loading badges…" until they arrive', async () => {
    const gate = deferred<Response>();
    stubRoutes(['/api/challenges/badges', () => gate.promise as unknown as Response]);

    const { container } = render(BadgesPage);

    expect(await screen.findByText('Loading badges…')).toBeTruthy();
    gate.resolve(json({ badges: catalog }));
    await waitFor(() => expect(shown(container).length).toBe(catalog.length));
  });

  it('says badges are temporarily unavailable on a 503', async () => {
    stubRoutes(['/api/challenges/badges', () => problem(HTTP_STATUS.unavailable)]);

    const { container } = render(BadgesPage);

    expect(await screen.findByText('Badges temporarily unavailable')).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
    await expectNoSeriousViolations(container);
  });
});
