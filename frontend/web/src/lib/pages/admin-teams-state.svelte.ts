// /admin/teams (specs/002 US2): one page of teams with their active member counts, and the create
// form. A 400 or a duplicate name (409) goes under the name field; anything else is the form's message.
import { TEAM_PAGE_SIZE } from '#lib/admin/constants.ts';
import { identityApi } from '#lib/api/identity.ts';
import type { AdminTeamPage } from '#lib/api/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { fieldError, formErrors } from '#lib/core/forms.ts';
import type { FormError } from '#lib/core/types.ts';
import { lastPageOf } from '#lib/core/query.ts';
import { adminMessages as m } from '#lib/messages/admin.ts';

/** The teams page's list and create form. */
export class AdminTeamsState {
  page = $state(1);
  readonly teams = new Area<AdminTeamPage>();
  name = $state('');
  fieldErrors = $state<Record<string, string[]>>({});
  message = $state<string | null>(null);
  created = $state<string | null>(null);
  saving = $state(false);

  /** The last page number, at least 1. */
  get lastPage(): number {
    return lastPageOf(this.teams.value);
  }

  /** The form's errors for tp-form-layout's summary. */
  get errors(): FormError[] {
    return formErrors(this.fieldErrors, { name: m.teamName });
  }

  /** The name field's error text, or null. */
  get nameError(): string | null {
    return fieldError(this.fieldErrors, 'name');
  }

  /** Reads `page`; the page number moves only once it is read. */
  async load(page: number = this.page): Promise<void> {
    await this.teams.run(
      () => identityApi.adminListTeams(page, TEAM_PAGE_SIZE),
      (result) => result.items.length === 0,
    );
    if (this.teams.state !== 'unavailable') {
      this.page = page;
    }
  }

  /** Creates a team from the form, then re-reads the current page to show it. */
  async create(): Promise<void> {
    if (this.saving) {
      return;
    }
    this.saving = true;
    this.fieldErrors = {};
    this.message = null;
    this.created = null;
    try {
      const team = await identityApi.adminCreateTeam({ name: this.name });
      this.created = team.name;
      this.name = '';
      await this.load();
    } catch (error) {
      if (hasStatus(error, HTTP_STATUS.badRequest)) {
        this.fieldErrors = error.fieldErrors;
      } else if (hasStatus(error, HTTP_STATUS.conflict)) {
        this.fieldErrors = { name: [error.detail] };
      } else {
        this.message = toMessage(error);
      }
    } finally {
      this.saving = false;
    }
  }
}
