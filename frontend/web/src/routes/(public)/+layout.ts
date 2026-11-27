// Sign-in and registration are for visitors. A signed-in user goes to the dashboard.
import { redirect } from '@sveltejs/kit';
import { session } from '#lib/session.svelte.ts';
import type { LayoutLoad } from './$types';

export const load: LayoutLoad = () => {
  if (session.isValid) {
    redirect(307, '/');
  }
};
