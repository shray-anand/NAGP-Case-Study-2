// Every page in (app) needs a valid session (FR-031). Without one, sign in and come back.
// A convenience only: the services enforce access themselves (FR-033).
import { redirect } from '@sveltejs/kit';
import { session } from '#lib/session.svelte.ts';
import { signInUrl } from '#lib/return-to.ts';
import type { LayoutLoad } from './$types';

export const load: LayoutLoad = ({ url }) => {
  if (!session.isValid) {
    session.signOut();
    redirect(307, signInUrl(url));
  }
};
