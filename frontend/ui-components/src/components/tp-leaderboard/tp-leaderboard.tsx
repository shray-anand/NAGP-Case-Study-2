// tp-leaderboard (FR-013, specs/005 contracts/ui-components.md): a challenge's team standings as a
// table, rendered in the order given: the service ranks and suppresses, never this component. The
// viewer's team is marked with words and aria-current, and tied teams repeat their rank number.
import { Component, Host, Prop, h, type VNode } from '@stencil/core';
import { formatDate } from '../../utils/dates';
import { BOARD_STATES, DEFAULT_RESULTS, FIGURE_COLUMNS } from './constants';
import { leaderboardMessages as m } from './messages';
import type { LeaderboardResults, LeaderboardRow, LeaderboardState } from './types';

/** A challenge's standings. */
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
  @Prop() results: LeaderboardResults = DEFAULT_RESULTS;

  /** `YYYY-MM-DD`: the day results become final, shown while they are provisional. */
  @Prop() finalOn?: string;

  /** What to show: the table, a loading text, or that standings can't be read right now. */
  @Prop() state: LeaderboardState = 'ready';

  /** The table caption. */
  @Prop() caption: string = m.caption;

  /** Renders the caption, the headers and either the rows or the state's message. */
  render(): VNode {
    const rows = Array.isArray(this.rows) ? this.rows : [];
    const message = this.message(rows);
    const line = this.resultsLine();
    return (
      <Host>
        <table part="table">
          <caption>
            <span class="title">{this.caption}</span>
            {line ? <span class="results">{line}</span> : null}
          </caption>
          <thead>
            <tr>
              {m.columns.map((column) => (
                <th scope="col">{column}</th>
              ))}
            </tr>
          </thead>
          {message === null ? <tbody>{rows.map((row) => this.row(row))}</tbody> : null}
        </table>
        {message === null ? null : <p class={`message ${this.known()}`}>{message}</p>}
      </Host>
    );
  }

  /** The state, or ready when it isn't one of the three. */
  private known(): LeaderboardState {
    return BOARD_STATES.includes(this.state) ? this.state : 'ready';
  }

  /** The text shown in place of the rows, or null when the rows show. */
  private message(rows: readonly LeaderboardRow[]): string | null {
    const state = this.known();
    if (state === 'loading') {
      return m.loading;
    }
    if (state === 'unavailable') {
      return m.unavailable;
    }
    return rows.length === 0 ? m.empty : null;
  }

  /** The line under the caption, or null while results are live. */
  private resultsLine(): string | null {
    switch (this.results) {
      case 'notStarted':
        return m.startsSoon;
      case 'provisional':
        return this.finalOn ? m.provisionalUntil(formatDate(this.finalOn)) : m.provisional;
      case 'final':
        return m.final;
      default:
        return null;
    }
  }

  /** One team's row: its figures, or one cell saying it has too few participants. */
  private row(row: LeaderboardRow): VNode {
    const own = this.ownTeamId !== undefined && row.teamId === this.ownTeamId;
    const parts = ['row', ...(own ? ['own-team'] : []), ...(row.ranked ? [] : ['unranked'])].join(' ');
    const team = (
      <th scope="row" class="team">
        <span class="name">{row.teamName}</span>
        {own ? <span class="own">{m.yourTeam}</span> : null}
      </th>
    );
    if (!row.ranked) {
      return (
        <tr part={parts} class={{ own, unranked: true }} aria-current={own ? 'true' : undefined}>
          <td class="rank"></td>
          {team}
          <td class="suppressed" colSpan={FIGURE_COLUMNS}>
            {m.notEnough}
          </td>
        </tr>
      );
    }
    return (
      <tr part={parts} class={{ own }} aria-current={own ? 'true' : undefined}>
        <td class="rank">{String(row.rank ?? '')}</td>
        {team}
        <td class="figure">{m.percent(row.percentComplete ?? 0)}</td>
        <td class="figure">{m.days(row.score ?? 0)}</td>
        <td class="figure">{m.participants(row.participants ?? 0)}</td>
      </tr>
    );
  }
}
