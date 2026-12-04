// Smoke checks for the local stack.
// Usage: node src/main.ts [all|health|gateway|db-isolation|api|correlation|dispatcher|identity|habits|streaks|challenges|notifications|signin-load|habits-load|streaks-load|challenges-load|notifications-load]
// `all` runs every check except the named-only ones (signin-load, habits-load, streaks-load, challenges-load, notifications-load).
import { readdir } from 'node:fs/promises';
import { CHECK_NAMES, NAMED_ONLY_CHECK_NAMES, registry, type CheckContext, type CheckName } from './registry.ts';

const checksDir = new URL('./checks/', import.meta.url);
for (const file of (await readdir(checksDir)).filter((f) => f.endsWith('.ts')).sort()) {
  await import(new URL(file, checksDir).href);
}

const known: readonly string[] = [...CHECK_NAMES, ...NAMED_ONLY_CHECK_NAMES];
const requested = process.argv[2] ?? 'all';
if (requested !== 'all' && !known.includes(requested)) {
  console.error(`Unknown check "${requested}". Use one of: all, ${known.join(', ')}.`);
  process.exit(2);
}
const names: readonly CheckName[] = requested === 'all' ? CHECK_NAMES : [requested as CheckName];

let failures = 0;
for (const name of names) {
  const check = registry.get(name);
  if (!check) {
    console.log(`SKIP ${name} (not implemented yet)`);
    continue;
  }
  const ctx: CheckContext = {
    async step(label, fn) {
      try {
        await fn();
        console.log(`PASS ${name}: ${label}`);
      } catch (error) {
        failures++;
        console.log(`FAIL ${name}: ${label} - ${error instanceof Error ? error.message : String(error)}`);
      }
    },
  };
  try {
    await check(ctx);
  } catch (error) {
    failures++;
    console.log(`FAIL ${name}: ${error instanceof Error ? error.message : String(error)}`);
  }
}

console.log(failures === 0 ? 'Smoke checks passed.' : `${failures} smoke check(s) failed.`);
process.exit(failures === 0 ? 0 : 1);
