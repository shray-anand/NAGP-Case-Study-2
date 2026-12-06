// Sign-in and registration are for visitors. A signed-in user goes to the dashboard.
import { redirect } from '@sveltejs/kit';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { session } from '#lib/session/session.svelte.ts';
import type { LayoutLoad } from './$types';

/** Lets a visitor through, or sends a signed-in caller to the dashboard. */
export const load: LayoutLoad = (): void => {
  if (session.isValid) {
    redirect(HTTP_STATUS.temporaryRedirect, '/');
  }
};
