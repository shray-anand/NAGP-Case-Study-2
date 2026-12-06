// Conventions rule 13 (FR-026): every frontend module starts with a short comment saying what it is
// for. Used by both workspaces' file-headers tests.
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative } from 'node:path';

/** The file types that need a header. */
const checked = /\.(ts|tsx|svelte|css|js|mjs)$/;

/** Folders never checked: dependencies, builds and generated code (clarification 2). */
const skipped = new Set(['node_modules', 'dist', 'www', 'build', '.svelte-kit', '.stencil', 'generated', 'loader']);

/** Generated files that sit beside hand-written ones. */
const generated = new Set(['components.d.ts']);

/**
 * Whether `content` opens with a comment: `//`, `/*` or, in a Svelte file, `<!--`.
 * @param {string} content
 * @returns {boolean}
 */
export function startsWithComment(content) {
  return /^(\/\/|\/\*|<!--)/.test(content.trimStart());
}

/**
 * The files under `root` (relative to it) that need a header and have none.
 * @param {string} root
 * @returns {string[]}
 */
export function filesWithoutHeader(root) {
  /** @type {string[]} */
  const missing = [];
  /** @param {string} dir */
  const walk = (dir) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      const path = join(dir, entry.name);
      const file = relative(root, path);
      if (entry.isDirectory()) {
        if (!skipped.has(entry.name)) walk(path);
      } else if (checked.test(entry.name) && !generated.has(entry.name)) {
        if (!startsWithComment(readFileSync(path, 'utf8'))) missing.push(file);
      }
    }
  };
  walk(root);
  return missing;
}
