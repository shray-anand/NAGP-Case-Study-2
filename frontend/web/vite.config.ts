import adapter from '@sveltejs/adapter-static';
import { sveltekit } from '@sveltejs/kit/vite';
import { svelteTesting } from '@testing-library/svelte/vite';
import { defineConfig } from 'vitest/config';

export default defineConfig({
  plugins: [
    // SvelteKit 3 reads its configuration here; there is no svelte.config.js.
    // The SPA fallback is 200.html (research R13), served by nginx locally and CloudFront in AWS.
    sveltekit({ adapter: adapter({ fallback: '200.html' }) }),
    svelteTesting(),
  ],
  test: {
    environment: 'jsdom',
    include: ['src/**/*.test.ts'],
    // Worker threads start much faster than forked processes. Under load (for example with
    // the Compose stack running) forked workers timed out on startup on Windows.
    pool: 'threads',
  },
});
