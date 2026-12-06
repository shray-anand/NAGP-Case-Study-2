// The team view is for managers and administrators. Others go to their own analytics
// (specs/006-insights-manager-view contracts/web-routes.md "Guard"). A convenience only: the Insight
// service refuses every team a caller may not read (FR-024).
import { redirect } from '@sveltejs/kit';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { session } from '#lib/session/session.svelte.ts';
import type { LayoutLoad } from './$types';

/** Lets the caller through, or redirects (see the file's header). */
export const load: LayoutLoad = async ({ parent }): Promise<void> => {
  // The (app) guard runs first, so a visitor without a session goes to sign-in, not to /analytics.
  await parent();
  if (session.role !== 'manager' && session.role !== 'admin') {
    redirect(HTTP_STATUS.temporaryRedirect, '/analytics');
  }
};
