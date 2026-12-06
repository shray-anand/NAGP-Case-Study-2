// /admin/challenges (specs/005 US1, FR-001 to FR-003, data-model.md section 18): the create form and
// every challenge of every status, each deletable after a confirmation. A challenge somebody has
// joined can't be deleted (409); the service enforces the role and every rule.
import { CHALLENGE_ADMIN_PAGE_SIZE } from '#lib/admin/constants.ts';
import { ChallengeForm } from '#lib/admin/challenge-form.svelte.ts';
import { challengeApi } from '#lib/api/challenge.ts';
import type { Challenge, ChallengePage } from '#lib/api/types.ts';
import { CHALLENGE_STATUSES } from '#lib/challenges/constants.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { localToday } from '#lib/core/dates.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { lastPageOf } from '#lib/core/query.ts';
import { adminMessages as m } from '#lib/messages/admin.ts';

/** The challenges page's form, list and pending delete. */
export class AdminChallengesState {
  readonly today: string;
  readonly form: ChallengeForm;
  page = $state(1);
  readonly challenges = new Area<ChallengePage>();
  /** A message per row, after a refused delete. */
  rowMessages = $state<Record<string, string>>({});
  deleting = $state<string | null>(null);
  pending = $state<Challenge | null>(null);

  constructor(today: string = localToday()) {
    this.today = today;
    this.form = new ChallengeForm(today);
  }

  /** The last page number, at least 1. */
  get lastPage(): number {
    return lastPageOf(this.challenges.value);
  }

  /** Reads `page` of challenges in every status; the page number moves only once it is read. */
  async load(page: number = this.page): Promise<void> {
    const query = { today: this.today, status: [...CHALLENGE_STATUSES], page, pageSize: CHALLENGE_ADMIN_PAGE_SIZE };
    await this.challenges.run(
      () => challengeApi.list(query),
      (result) => result.items.length === 0,
    );
    if (this.challenges.state !== 'unavailable') {
      this.page = page;
    }
  }

  /** Creates a challenge from the form, then re-reads the list to show it. */
  async create(): Promise<void> {
    if (await this.form.submit()) {
      await this.load();
    }
  }

  /** Asks to confirm deleting `challenge`. */
  ask(challenge: Challenge): void {
    if (this.deleting === null) {
      this.pending = challenge;
    }
  }

  /** The administrator kept the challenge. */
  cancel(): void {
    this.pending = null;
  }

  /** Deletes the confirmed challenge; a refusal shows in its row. */
  async confirm(): Promise<void> {
    const challenge = this.pending;
    this.pending = null;
    if (!challenge) {
      return;
    }
    this.deleting = challenge.id;
    this.rowMessages = Object.fromEntries(Object.entries(this.rowMessages).filter(([id]) => id !== challenge.id));
    try {
      await challengeApi.remove(challenge.id);
      await this.load();
    } catch (error) {
      if (hasStatus(error, HTTP_STATUS.notFound)) {
        await this.load();
      } else {
        const message = hasStatus(error, HTTP_STATUS.conflict) ? m.hasParticipants : toMessage(error);
        this.rowMessages = { ...this.rowMessages, [challenge.id]: message };
      }
    } finally {
      this.deleting = null;
    }
  }
}
