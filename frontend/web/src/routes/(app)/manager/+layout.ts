// The team view is for managers and administrators. Others go to their own analytics
// (specs/006-insights-manager-view contracts/web-routes.md "Guard"). A convenience only: the Insight
// service refuses every team a caller may not read (FR-024).
import { redirect } from '@sveltejs/kit';
import { session } from '#lib/session.svelte.ts';
import type { LayoutLoad } from './$types';

export const load: LayoutLoad = async ({ parent }) => {
  // The (app) guard runs first, so a visitor without a session goes to sign-in, not to /analytics.
  await parent();
  if (session.role !== 'manager' && session.role !== 'admin') {
    redirect(307, '/analytics');
  }
};
