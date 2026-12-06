// The navigation's types (contracts/web-routes.md).
import type { Snippet } from 'svelte';

/** One link in the main navigation. */
export interface NavLink {
  href: string;
  label: string;
}

/** AppShell's properties: the page it frames. */
export interface AppShellProps {
  children: Snippet;
}
