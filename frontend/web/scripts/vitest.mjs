// Runs the Vitest CLI from the working directory's canonical path.
//
// On Windows a terminal can report the drive letter in lower case ("c:\..."). ES module URLs are
// case-sensitive, so Node then loads Vite twice (once as file:///c:/..., once as file:///C:/...),
// and SvelteKit's Vite plugin fails with vite_ssr_environment_not_runnable. Elsewhere this is a
// no-op.
import { realpathSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { pathToFileURL } from 'node:url';

const cwd = realpathSync.native(process.cwd());
process.chdir(cwd);

// Resolve Vitest from the canonical directory, not from this file's possibly lower-case URL.
const require = createRequire(join(cwd, 'package.json'));
const vitestDir = dirname(require.resolve('vitest/package.json'));
await import(pathToFileURL(join(vitestDir, 'vitest.mjs')).href);
