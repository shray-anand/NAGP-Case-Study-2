// The administration area is for administrators. Others go to the dashboard. A convenience only:
// the Identity service refuses every /admin operation to non-administrators (FR-033).
import { redirect } from '@sveltejs/kit';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { session } from '#lib/session/session.svelte.ts';
import type { LayoutLoad } from './$types';

/** Lets the caller through, or redirects (see the file's header). */
export const load: LayoutLoad = async ({ parent }): Promise<void> => {
  // The (app) guard runs first, so a visitor without a session goes to sign-in, not to /.
  await parent();
  if (session.role !== 'admin') {
    redirect(HTTP_STATUS.temporaryRedirect, '/');
  }
};
