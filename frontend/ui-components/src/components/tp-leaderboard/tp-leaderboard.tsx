import { Component, Host, Prop, h } from '@stencil/core';
import { formatDate } from '../../utils/dates';

export type LeaderboardState = 'ready' | 'loading' | 'unavailable';
export type LeaderboardResults = 'notStarted' | 'live' | 'provisional' | 'final';

/**
 * One team's standing as the service returns it, plus the team's display name. When `ranked` is
 * false the team has fewer than 3 participants and every figure is null (FR-016).
 */
export interface LeaderboardRow {
  teamId: string;
  teamName: string;
  ranked: boolean;
  rank: number | null;
  percentComplete: number | null;
  score: number | null;
  participants: number | null;
}

const STATES: readonly LeaderboardState[] = ['ready', 'loading', 'unavailable'];

/** "1 day", "4 days". */
function dayCount(count: number): string {
  return count === 1 ? '1 day' : `${count} days`;
}

/** "1 participant", "3 participants". */
function participantCount(count: number): string {
  return count === 1 ? '1 participant' : `${count} participants`;
}

/**
 * A challenge's team standings as a table (specs/005-challenges-leaderboards-badges
 * contracts/ui-components.md). It renders the rows it is given, in their order: the service ranks
 * and suppresses, never this component. The viewer's team is marked with words and aria-current,
 * so colour is never the only signal, and tied teams repeat their rank number.
 */
@Component({
  tag: 'tp-leaderboard',
  styleUrl: 'tp-leaderboard.css',
  shadow: true,
})
export class TpLeaderboard {
  /** The standings in display order. */
  @Prop() rows: LeaderboardRow[] = [];

  /** The viewer's team, highlighted and marked "Your team". */
  @Prop() ownTeamId?: string;

  /** Whether the standings can still change; shown under the caption. */
  @Prop() results: LeaderboardResults = 'live';

  /** `YYYY-MM-DD`: the day results become final, shown while they are provisional. */
  @Prop() finalOn?: string;

  /** What to show: the table, a loading text, or that standings can't be read right now. */
  @Prop() state: LeaderboardState = 'ready';

  /** The table caption. */
  @Prop() caption: string = 'Team standings';

  private resultsLine(): string | null {
    switch (this.results) {
      case 'notStarted':
        return 'Starts soon';
      case 'provisional':
        return this.finalOn
          ? `Provisional until ${formatDate(this.finalOn)}: late days can still be logged`
          : 'Provisional: late days can still be logged';
      case 'final':
        return 'Final results';
      default:
        return null;
    }
  }

  private row(row: LeaderboardRow) {
    const own = this.ownTeamId !== undefined && row.teamId === this.ownTeamId;
    const parts = ['row', ...(own ? ['own-team'] : []), ...(row.ranked ? [] : ['unranked'])].join(' ');
    const team = (
      <th scope="row" class="team">
        <span class="name">{row.teamName}</span>
        {own ? <span class="own">Your team</span> : null}
      </th>
    );
    if (!row.ranked) {
      return (
        <tr part={parts} class={{ own, unranked: true }} aria-current={own ? 'true' : undefined}>
          <td class="rank"></td>
          {team}
          <td class="suppressed" colSpan={3}>
            Not enough participants yet
          </td>
        </tr>
      );
    }
    return (
      <tr part={parts} class={{ own }} aria-current={own ? 'true' : undefined}>
        <td class="rank">{String(row.rank ?? '')}</td>
        {team}
        <td class="figure">{`${row.percentComplete ?? 0}%`}</td>
        <td class="figure">{dayCount(row.score ?? 0)}</td>
        <td class="figure">{participantCount(row.participants ?? 0)}</td>
      </tr>
    );
  }

  render() {
    const state = STATES.includes(this.state) ? this.state : 'ready';
    const rows = Array.isArray(this.rows) ? this.rows : [];
    const line = this.resultsLine();
    const caption = (
      <caption>
        <span class="title">{this.caption}</span>
        {line ? <span class="results">{line}</span> : null}
      </caption>
    );

    let message: string | null = null;
    if (state === 'loading') {
      message = 'Loading standings…';
    } else if (state === 'unavailable') {
      message = 'Standings temporarily unavailable';
    } else if (rows.length === 0) {
      message = 'No team has joined yet. Be the first.';
    }

    return (
      <Host>
        <table part="table">
          {caption}
          <thead>
            <tr>
              <th scope="col">Rank</th>
              <th scope="col">Team</th>
              <th scope="col">Complete</th>
              <th scope="col">Days</th>
              <th scope="col">Participants</th>
            </tr>
          </thead>
          {message === null ? <tbody>{rows.map((row) => this.row(row))}</tbody> : null}
        </table>
        {message === null ? null : <p class={`message ${state}`}>{message}</p>}
      </Host>
    );
  }
}
