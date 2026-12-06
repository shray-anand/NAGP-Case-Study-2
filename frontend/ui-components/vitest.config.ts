// The library's tests: unit tests in Node and component specs against the built custom elements.
import { defineVitestConfig } from '@stencil/vitest/config';
import { SCOPED_COMPONENTS } from './constants.ts';

/** The spec files of the scoped components. */
const scopedSpecs = SCOPED_COMPONENTS.map((tag) => `src/components/${tag}/*.spec.tsx`);

export default defineVitestConfig({
  stencilConfig: './stencil.config.ts',
  test: {
    projects: [
      {
        // Plain unit tests, such as the token contrast check.
        test: {
          name: 'unit',
          include: ['src/**/*.test.ts'],
          environment: 'node',
        },
      },
      {
        // The shadow components' specs against the built custom elements (`stencil-test --prod`).
        test: {
          name: 'spec',
          include: ['src/**/*.spec.tsx'],
          exclude: scopedSpecs,
          environment: 'stencil',
          setupFiles: ['./vitest-setup.ts'],
        },
      },
      {
        // The scoped components' specs in jsdom, as the app renders them: Stencil's mock document
        // drops the slotted nodes of a scoped component with slot fixes on (research R2).
        test: {
          name: 'scoped',
          include: scopedSpecs,
          environment: 'jsdom',
          setupFiles: ['./vitest-setup.ts'],
        },
      },
    ],
  },
});
