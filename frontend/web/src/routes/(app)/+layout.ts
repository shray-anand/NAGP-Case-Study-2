// Every page in (app) needs a valid session (FR-031). Without one, sign in and come back.
// A convenience only: the services enforce access themselves (FR-033).
import { redirect } from '@sveltejs/kit';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { session } from '#lib/session/session.svelte.ts';
import { signInUrl } from '#lib/core/return-to.ts';
import type { LayoutLoad } from './$types';

/** Lets a signed-in caller through, or sends them to sign in with a way back. */
export const load: LayoutLoad = ({ url }): void => {
  if (!session.isValid) {
    session.signOut();
    redirect(HTTP_STATUS.temporaryRedirect, signInUrl(url));
  }
};
