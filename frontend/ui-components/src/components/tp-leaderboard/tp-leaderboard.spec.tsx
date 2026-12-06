// tp-leaderboard behaviour (specs/005-challenges-leaderboards-badges contracts/ui-components.md).
import { describe, expect, h, it, render } from '@stencil/vitest';
import { RANKED_PARTICIPANTS } from '../../tests/constants';
import type { LeaderboardSpecProps, RankedFigures } from '../../tests/types';
import type { LeaderboardRow, LeaderboardState } from './types';

const ranked = (teamId: string, figures: RankedFigures): LeaderboardRow => ({
  teamId,
  teamName: `Team ${teamId}`,
  ranked: true,
  participants: RANKED_PARTICIPANTS,
  ...figures,
});

const unranked = (teamId: string): LeaderboardRow => ({
  teamId,
  teamName: `Team ${teamId}`,
  ranked: false,
  rank: null,
  percentComplete: null,
  score: null,
  participants: null,
});

async function board(props: LeaderboardSpecProps): Promise<ShadowRoot> {
  // Unknown states and results are passed on purpose, to check the fallbacks.
  const { root } = await render(
    <tp-leaderboard
      rows={props.rows}
      ownTeamId={props.ownTeamId}
      // Stencil's base HTML typings declare a numeric `results` attribute (an old <input type=search>
      // attribute), which clashes with this prop in JSX only; the component reads its own prop.
      results={props.results as never}
      finalOn={props.finalOn}
      state={props.state as LeaderboardState}
      caption={props.caption}
    />,
  );
  return (root as HTMLElement).shadowRoot!;
}

/** The text of each cell of each body row, whitespace collapsed. */
const cells = (shadow: ShadowRoot) =>
  [...shadow.querySelectorAll('tbody tr')].map((row) =>
    [...row.querySelectorAll('td, th')].map((cell) => (cell.textContent ?? '').replace(/\s+/g, ' ').trim()),
  );

const formatted = (date: string) =>
  new Date(`${date}T00:00:00Z`).toLocaleDateString(undefined, {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  });

describe('tp-leaderboard rows', () => {
  it('shows a ranked row with rank, name, percent, days and participants', async () => {
    const shadow = await board({ rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 })] });
    expect(cells(shadow)).toEqual([['1', 'Team a', '33%', '1 day', '3 participants']]);
  });

  it('uses plural days for any other score', async () => {
    const shadow = await board({ rows: [ranked('a', { rank: 1, percentComplete: 50, score: 4, participants: 4 })] });
    expect(cells(shadow)).toEqual([['1', 'Team a', '50%', '4 days', '4 participants']]);
  });

  it('repeats the rank for ties, in the order given', async () => {
    const shadow = await board({
      rows: [
        ranked('a', { rank: 1, percentComplete: 50, score: 3 }),
        ranked('b', { rank: 1, percentComplete: 50, score: 3 }),
        ranked('c', { rank: 3, percentComplete: 10, score: 1 }),
      ],
    });
    expect(cells(shadow).map((row) => row[0])).toEqual(['1', '1', '3']);
    expect(cells(shadow).map((row) => row[1])).toEqual(['Team a', 'Team b', 'Team c']);
  });

  it('shows an unranked row without figures, one cell spanning them', async () => {
    const shadow = await board({ rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 }), unranked('b')] });
    expect(cells(shadow)[1]).toEqual(['', 'Team b', 'Not enough participants yet']);
    const spanning = shadow.querySelectorAll('tbody tr')[1]!.querySelector('td[colspan]');
    expect(spanning?.getAttribute('colspan')).toBe('3');
  });

  it('marks the own team with aria-current and the visible words "Your team"', async () => {
    const shadow = await board({
      rows: [
        ranked('a', { rank: 1, percentComplete: 33, score: 1 }),
        ranked('b', { rank: 2, percentComplete: 0, score: 0 }),
      ],
      ownTeamId: 'b',
    });
    const rows = [...shadow.querySelectorAll('tbody tr')];
    expect(rows[0]!.getAttribute('aria-current')).toBeNull();
    expect(rows[1]!.getAttribute('aria-current')).toBe('true');
    expect(rows[1]!.textContent).toContain('Your team');
    expect(rows[0]!.textContent).not.toContain('Your team');
  });

  it('marks an unranked own team too', async () => {
    const shadow = await board({ rows: [unranked('b')], ownTeamId: 'b' });
    const row = shadow.querySelector('tbody tr')!;
    expect(row.getAttribute('aria-current')).toBe('true');
    expect(row.textContent).toContain('Your team');
    expect(row.textContent).toContain('Not enough participants yet');
  });

  it('renders team names as text, never as HTML', async () => {
    const row = {
      ...ranked('a', { rank: 1, percentComplete: 10, score: 1 }),
      teamName: '<img src=x onerror=alert(1)>',
    };
    const shadow = await board({ rows: [row] });
    expect(shadow.querySelector('tbody img')).toBeNull();
    expect(cells(shadow)[0]![1]).toBe('<img src=x onerror=alert(1)>');
  });
});

describe('tp-leaderboard states', () => {
  it('invites the first team when there are no rows', async () => {
    const shadow = await board({ rows: [] });
    expect(shadow.querySelector('.message')?.textContent).toBe('No team has joined yet. Be the first.');
    expect(shadow.querySelector('tbody tr')).toBeNull();
  });

  it('defaults to no rows', async () => {
    const shadow = await board({});
    expect(shadow.querySelector('.message')?.textContent).toBe('No team has joined yet. Be the first.');
  });

  it('shows "Loading standings…" while loading', async () => {
    const shadow = await board({ rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 })], state: 'loading' });
    expect(shadow.querySelector('.message')?.textContent).toBe('Loading standings…');
    expect(shadow.querySelector('tbody tr')).toBeNull();
  });

  it('shows "Standings temporarily unavailable" in the muted style', async () => {
    const shadow = await board({
      rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 })],
      state: 'unavailable',
    });
    const message = shadow.querySelector('.message')!;
    expect(message.textContent).toBe('Standings temporarily unavailable');
    expect(message.classList.contains('unavailable')).toBe(true);
    expect(shadow.querySelector('tbody tr')).toBeNull();
  });

  it('renders an unknown state as ready', async () => {
    const shadow = await board({ rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 })], state: 'exploded' });
    expect(cells(shadow).length).toBe(1);
  });
});

describe('tp-leaderboard caption', () => {
  it('uses "Team standings" by default, with no status line while live', async () => {
    const shadow = await board({ rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 })] });
    expect(shadow.querySelector('caption .title')?.textContent).toBe('Team standings');
    expect(shadow.querySelector('caption .results')).toBeNull();
  });

  it('takes its own caption', async () => {
    const shadow = await board({
      rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 })],
      caption: 'January Move',
    });
    expect(shadow.querySelector('caption .title')?.textContent).toBe('January Move');
  });

  it.each([
    ['notStarted', 'Starts soon'],
    ['final', 'Final results'],
  ])('says "%s" as "%s"', async (results, line) => {
    const shadow = await board({ rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 })], results });
    expect(shadow.querySelector('caption .results')?.textContent).toBe(line);
  });

  it('says until when provisional results can change', async () => {
    const shadow = await board({
      rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 })],
      results: 'provisional',
      finalOn: '2027-01-10',
    });
    expect(shadow.querySelector('caption .results')?.textContent).toBe(
      `Provisional until ${formatted('2027-01-10')}: late days can still be logged`,
    );
  });

  it('shows the status line in the empty state too', async () => {
    const shadow = await board({ rows: [], results: 'notStarted' });
    expect(shadow.querySelector('caption .results')?.textContent).toBe('Starts soon');
  });
});

describe('tp-leaderboard accessibility', () => {
  it('is a real table with a caption and column headers', async () => {
    const shadow = await board({ rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 })] });
    const table = shadow.querySelector('table')!;
    expect(table.querySelector('caption')).not.toBeNull();
    const headers = [...table.querySelectorAll('thead th')];
    expect(headers.map((th) => th.getAttribute('scope'))).toEqual(['col', 'col', 'col', 'col', 'col']);
    expect(headers.map((th) => th.textContent)).toEqual(['Rank', 'Team', 'Complete', 'Days', 'Participants']);
  });
});

describe('tp-leaderboard styling hooks', () => {
  it('exposes the table, row, own-team and unranked parts', async () => {
    const shadow = await board({
      rows: [ranked('a', { rank: 1, percentComplete: 33, score: 1 }), unranked('b')],
      ownTeamId: 'a',
    });
    expect(shadow.querySelector('table')?.getAttribute('part')).toBe('table');
    const rows = [...shadow.querySelectorAll('tbody tr')];
    expect(rows[0]!.getAttribute('part')).toBe('row own-team');
    expect(rows[1]!.getAttribute('part')).toBe('row unranked');
  });
});
