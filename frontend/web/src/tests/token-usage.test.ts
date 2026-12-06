// @vitest-environment node
// Conventions rule 7 (FR-022, SC-004): the app's and the library's styles take every colour, size,
// spacing, radius, shadow, duration, easing and stacking order from the tokens, and use no all-caps
// text or gradients (FR-005). Only tokens.css holds literals; @media conditions may repeat a size.
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';
import { STYLE_ROOTS } from './constants.ts';
import { scan, styleSources } from './style-scan.ts';

const here = fileURLToPath(new URL('.', import.meta.url));

describe('token usage (rule 7)', () => {
  it('finds no literal colours, lengths, durations, easings or z-index values in the app and the library', () => {
    const sources = STYLE_ROOTS.flatMap((root) => styleSources(join(here, root), here));
    expect(sources.some(({ file }) => file.includes('ui-components'))).toBe(true);
    expect(sources.some(({ file }) => file.endsWith('.svelte'))).toBe(true);
    expect(sources.flatMap(({ file, css }) => scan(css, file))).toEqual([]);
  });

  it('detects the literals it is meant to catch', () => {
    const css = `
      .a { color: #fff; }
      .b { background: rgb(0 0 0 / 0.5); }
      .c { border-color: red; }
      .d { padding: 16px; }
      .e { margin: 0 1rem; }
      .f { border-radius: 4px; }
      .g { box-shadow: 0 1px 2px var(--tp-color-border); }
      .h { font-size: 1.25em; }
      .i { transition: opacity 200ms; }
      .j { animation: pulse var(--tp-motion-duration-short) ease-in-out; }
      .k { transition-timing-function: cubic-bezier(0.2, 0, 0, 1); }
      .l { z-index: 10; }
      .m { text-transform: uppercase; }
      .n { background: linear-gradient(var(--tp-color-surface), var(--tp-color-text)); }
      .o { stroke-width: 2; }`;
    expect(scan(css, 'sample').map((f) => f.declaration.split(':')[0])).toEqual([
      'color',
      'background',
      'border-color',
      'padding',
      'margin',
      'border-radius',
      'box-shadow',
      'font-size',
      'transition',
      'animation',
      'transition-timing-function',
      'z-index',
      'text-transform',
      'background',
      'stroke-width',
    ]);
  });

  it('allows tokens, zero and keywords', () => {
    const css = `
      .a { color: var(--tp-color-text); padding: var(--tp-space-4) 0; margin: 0 auto; }
      .b { border: 1px solid var(--tp-color-border); max-inline-size: 64rem; }
      .c { background: transparent; color: currentColor; }
      .d { transition: opacity var(--tp-motion-duration-short) var(--tp-motion-easing); z-index: var(--tp-z-menu); }
      .e { text-transform: none; stroke-width: var(--tp-size-ring-stroke); }`;
    expect(scan(css, 'sample')).toEqual([]);
  });

  it('reads inline styles, JSX style objects and SVG paint attributes from markup', () => {
    const dir = mkdtempSync(join(tmpdir(), 'token-usage-'));
    writeFileSync(join(dir, 'Inline.svelte'), '<div style="padding: 12px"></div>');
    writeFileSync(
      join(dir, 'inline.tsx'),
      `<div style={{ marginTop: '8px' }}><rect fill="#ff0000" stroke-width="3" /></div>`,
    );
    const sources = styleSources(dir, dir);
    rmSync(dir, { recursive: true });
    expect(sources.flatMap(({ file, css }) => scan(css, file)).map((f) => f.declaration)).toEqual([
      'padding: 12px',
      'margin-top: 8px',
      'fill: #ff0000',
      'stroke-width: 3',
    ]);
  });
});
