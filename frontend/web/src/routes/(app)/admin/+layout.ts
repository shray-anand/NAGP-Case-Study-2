// The administration area is for administrators. Others go to the dashboard. A convenience only:
// the Identity service refuses every /admin operation to non-administrators (FR-033).
import { redirect } from '@sveltejs/kit';
import { session } from '#lib/session.svelte.ts';
import type { LayoutLoad } from './$types';

export const load: LayoutLoad = async ({ parent }) => {
  // The (app) guard runs first, so a visitor without a session goes to sign-in, not to /.
  await parent();
  if (session.role !== 'admin') {
    redirect(307, '/');
  }
};
