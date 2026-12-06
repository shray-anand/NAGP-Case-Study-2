// The token scan behind conventions rule 7 (FR-022, SC-004): every style in the app and the library
// takes its colours, sizes, spacing, radii, shadows, durations, easings and stacking from tokens.
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative } from 'node:path';
import {
  BANNED_STYLE,
  COLOUR_LITERAL,
  LENGTH_LITERAL,
  MOTION_LITERAL,
  MOTION_PROPERTIES,
  TOKEN_FILE,
  TOKEN_PROPERTIES,
  Z_INDEX_LITERAL,
} from './constants.ts';
import type { StyleFinding, StyleSource } from './types.ts';

/** The declarations in a stylesheet, without comments. `@media` conditions aren't declarations. */
function declarations(css: string): string[] {
  return css
    .replace(/\/\*[\s\S]*?\*\//g, '')
    .split(/[;{}]/)
    .map((part) => part.trim())
    .filter((part) => /^[a-z-]+\s*:/i.test(part) && !part.startsWith('--'));
}

/** Every literal in one stylesheet or style fragment. */
export function scan(css: string, file: string): StyleFinding[] {
  const findings: StyleFinding[] = [];
  const found = (declaration: string, problem: string): number => findings.push({ file, declaration, problem });
  for (const declaration of declarations(css)) {
    const [rawProperty, ...rest] = declaration.split(':');
    const property = rawProperty!.trim().toLowerCase();
    const value = rest.join(':').replace(/var\([^)]*\)/g, '');
    if (COLOUR_LITERAL.test(value)) found(declaration, 'colour literal (use a --tp-color-* token)');
    if (TOKEN_PROPERTIES.test(property) && LENGTH_LITERAL.test(value)) {
      found(declaration, 'length literal (use a space, font, size, radius or elevation token)');
    }
    if (MOTION_PROPERTIES.test(property) && MOTION_LITERAL.test(value)) {
      found(declaration, 'duration or easing literal (use a --tp-motion-* token)');
    }
    if (property === 'z-index' && Z_INDEX_LITERAL.test(value))
      found(declaration, 'z-index literal (use a --tp-z-* token)');
    if (BANNED_STYLE.test(declaration)) found(declaration, 'all-caps text or a gradient (FR-005)');
  }
  return findings;
}

/** Style fragments written in a component's markup: inline styles and SVG paint attributes. */
function inlineStyles(content: string): string[] {
  const fragments = [...content.matchAll(/\sstyle="([^"]*)"/g)].map((match) => match[1]!);
  // JSX style objects: { key: 'value' } becomes key: value.
  for (const match of content.matchAll(/style=\{\{([^}]*)\}\}/g)) {
    fragments.push(
      match[1]!.replace(/([a-z][A-Za-z]*)\s*:\s*['"`]([^'"`]*)['"`]/g, (_, key: string, value: string) => {
        return `${key.replace(/[A-Z]/g, (c) => `-${c.toLowerCase()}`)}: ${value};`;
      }),
    );
  }
  for (const match of content.matchAll(/\s(fill|stroke|stroke-width)=["']([^"']*)["']/g)) {
    fragments.push(`${match[1]}: ${match[2]};`);
  }
  return fragments;
}

/** Every stylesheet and style fragment under `dir`, reported relative to `base`. */
export function styleSources(dir: string, base: string): StyleSource[] {
  const sources: StyleSource[] = [];
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name);
    const file = relative(base, path);
    if (entry.isDirectory()) {
      sources.push(...styleSources(path, base));
    } else if (entry.name.endsWith('.css') && entry.name !== TOKEN_FILE) {
      sources.push({ file, css: readFileSync(path, 'utf8') });
    } else if (entry.name.endsWith('.svelte') || entry.name.endsWith('.tsx')) {
      const content = readFileSync(path, 'utf8');
      for (const match of content.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)) {
        sources.push({ file, css: match[1]! });
      }
      sources.push(...inlineStyles(content).map((css) => ({ file, css })));
    }
  }
  return sources;
}
