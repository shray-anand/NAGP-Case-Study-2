// The sign-in form (specs/002 US1, FR-012, FR-036): email and password, then the session and the
// account, then a safe returnTo. A 401 shows one message for every failure, never the problem body.
import { identityApi } from '#lib/api/identity.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { FormState } from '#lib/core/form.svelte.ts';
import { safeReturnTo } from '#lib/core/return-to.ts';
import { authMessages as m } from '#lib/messages/auth.ts';
import { session } from '#lib/session/session.svelte.ts';

/** The sign-in form's fields; `submit` signs in and says where to go. */
export class SignInForm extends FormState<'email' | 'password'> {
  email = $state('');
  password = $state('');

  constructor() {
    super({ email: m.labels.email, password: m.labels.password });
  }

  /** Signs in; the page to go to, or null with the errors shown and no session kept. */
  async submit(returnTo: string | null): Promise<string | null> {
    let target: string | null = null;
    await this.send(
      async () => {
        session.signIn(await identityApi.signIn({ email: this.email, password: this.password }));
        session.setProfile(await identityApi.me());
        target = safeReturnTo(returnTo);
      },
      (error) => {
        session.signOut();
        if (hasStatus(error, HTTP_STATUS.badRequest)) {
          this.fieldErrors = error.fieldErrors;
        } else {
          this.message = hasStatus(error, HTTP_STATUS.unauthorized) ? m.signInFailed : toMessage(error);
        }
      },
    );
    return target;
  }
}
