// The app's build and test settings: SvelteKit with the static adapter, and Vitest's two projects
// (page tests with the scoped library components registered, and the registration test).
import adapter from '@sveltejs/adapter-static';
import { sveltekit } from '@sveltejs/kit/vite';
import { svelteTesting } from '@testing-library/svelte/vite';
import { defineConfig } from 'vitest/config';

// The AWS deployment builds with TEAMPULSE_VERSION set to the image tag, so an unchanged commit builds
// identical files (specs/008-aws-deployment R2, FR-005). Without it, SvelteKit's default (the build
// time) applies.
const versionName = process.env.TEAMPULSE_VERSION?.trim();

export default defineConfig({
  plugins: [
    // SvelteKit 3 reads its configuration here; there is no svelte.config.js.
    // The SPA fallback is 200.html (research R13), served by nginx locally and CloudFront in AWS.
    sveltekit({
      adapter: adapter({ fallback: '200.html' }),
      ...(versionName ? { version: { name: versionName } } : {}),
    }),
    svelteTesting(),
  ],
  test: {
    environment: 'jsdom',
    // Worker threads start much faster than forked processes. Under load (for example with
    // the Compose stack running) forked workers timed out on startup on Windows.
    pool: 'threads',
    projects: [
      {
        // Page and module tests, with the component library registered (research R2).
        extends: true,
        test: {
          name: 'app',
          include: ['src/**/*.test.ts'],
          exclude: ['src/tests/components-registered.test.ts'],
          // The testing library's cleanup is listed again: a project's setupFiles replace the root's.
          setupFiles: ['@testing-library/svelte/vitest', './src/tests/setup.ts'],
        },
      },
      {
        // The init hook's own registration, checked from a clean registry.
        extends: true,
        test: {
          name: 'registration',
          include: ['src/tests/components-registered.test.ts'],
          setupFiles: ['@testing-library/svelte/vitest'],
        },
      },
    ],
  },
});
