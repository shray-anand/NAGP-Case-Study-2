// The registration form (specs/002 US3, FR-036): email, display name, password and team, from every
// page of the team list. Success signs in and loads the account; a 400 goes under each field.
import { identityApi } from '#lib/api/identity.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { FormState } from '#lib/core/form.svelte.ts';
import { authMessages as m } from '#lib/messages/auth.ts';
import { session } from '#lib/session/session.svelte.ts';
import type { TeamRef } from '#lib/api/types.ts';

/** The registration form's fields and the teams to choose from. */
export class RegisterForm extends FormState<'email' | 'displayName' | 'password' | 'teamId'> {
  email = $state('');
  displayName = $state('');
  password = $state('');
  teamId = $state('');
  readonly teams = new Area<TeamRef[]>();

  constructor() {
    super(m.labels);
  }

  /** Reads every team; a failure is the form's message, with no team to choose. */
  async loadTeams(): Promise<void> {
    await this.teams.run(() => identityApi.allTeams());
    if (this.teams.state === 'unavailable') {
      this.message = this.teams.message;
    }
  }

  /** Registers and signs in; true on success, else the errors are shown. */
  async submit(): Promise<boolean> {
    let registered = false;
    const body = { email: this.email, displayName: this.displayName, password: this.password, teamId: this.teamId };
    await this.send(
      async () => {
        session.signIn(await identityApi.register(body));
        session.setProfile(await identityApi.me());
        registered = true;
      },
      (error) => {
        if (hasStatus(error, HTTP_STATUS.badRequest)) {
          this.fieldErrors = error.fieldErrors;
        } else {
          session.signOut();
          this.message = toMessage(error);
        }
      },
    );
    return registered;
  }
}
