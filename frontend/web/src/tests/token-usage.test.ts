// @vitest-environment node
// FR-031: the app's styles use design tokens, never literal values that a token covers
// (research R13). Scans every .svelte style block and every .css file under src/.
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';

const SRC = fileURLToPath(new URL('..', import.meta.url));

// The CSS named colours (CSS Color 4), except the keywords that carry no colour value.
const NAMED_COLOURS = `aliceblue antiquewhite aqua aquamarine azure beige bisque black blanchedalmond blue
blueviolet brown burlywood cadetblue chartreuse chocolate coral cornflowerblue cornsilk crimson cyan
darkblue darkcyan darkgoldenrod darkgray darkgreen darkgrey darkkhaki darkmagenta darkolivegreen
darkorange darkorchid darkred darksalmon darkseagreen darkslateblue darkslategray darkslategrey
darkturquoise darkviolet deeppink deepskyblue dimgray dimgrey dodgerblue firebrick floralwhite
forestgreen fuchsia gainsboro ghostwhite gold goldenrod gray green greenyellow grey honeydew hotpink
indianred indigo ivory khaki lavender lavenderblush lawngreen lemonchiffon lightblue lightcoral
lightcyan lightgoldenrodyellow lightgray lightgreen lightgrey lightpink lightsalmon lightseagreen
lightskyblue lightslategray lightslategrey lightsteelblue lightyellow lime limegreen linen magenta
maroon mediumaquamarine mediumblue mediumorchid mediumpurple mediumseagreen mediumslateblue
mediumspringgreen mediumturquoise mediumvioletred midnightblue mintcream mistyrose moccasin
navajowhite navy oldlace olive olivedrab orange orangered orchid palegoldenrod palegreen
paleturquoise palevioletred papayawhip peachpuff peru pink plum powderblue purple rebeccapurple red
rosybrown royalblue saddlebrown salmon sandybrown seagreen seashell sienna silver skyblue slateblue
slategray slategrey snow springgreen steelblue tan teal thistle tomato turquoise violet wheat white
whitesmoke yellow yellowgreen`.split(/\s+/);

const COLOUR_LITERAL = new RegExp(
  `#[0-9a-f]{3,8}\\b|\\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\\(|\\b(?:${NAMED_COLOURS.join('|')})\\b`,
  'i',
);

// Spacing, font size, radius and shadow: the properties the space, font, radius and elevation
// tokens cover.
const TOKEN_PROPERTIES =
  /^(?:margin|padding|gap|row-gap|column-gap|inset|font-size|font|border-radius|box-shadow|(?:margin|padding|inset)-[a-z-]+|border-[a-z-]+-radius)$/;
// A non-zero length, such as 16px, 1.5rem or 2em. Zero needs no token.
const LENGTH_LITERAL = /(?<![\w-])(?:\d*\.)?\d+(?:px|rem|em|pt|pc|ch|ex|vh|vw|vmin|vmax|cm|mm|in)\b/i;

interface Finding {
  file: string;
  declaration: string;
  problem: string;
}

/** The declarations in a stylesheet, without comments. */
function declarations(css: string): string[] {
  return css
    .replace(/\/\*[\s\S]*?\*\//g, '')
    .split(/[;{}]/)
    .map((part) => part.trim())
    .filter((part) => /^[a-z-]+\s*:/i.test(part) && !part.startsWith('--'));
}

/** Every finding in one stylesheet. Exported shape is tested below so the scan can't pass vacuously. */
function scan(css: string, file: string): Finding[] {
  const findings: Finding[] = [];
  for (const declaration of declarations(css)) {
    const [rawProperty, ...rest] = declaration.split(':');
    const property = rawProperty!.trim().toLowerCase();
    const value = rest.join(':').replace(/var\([^)]*\)/g, '');
    if (COLOUR_LITERAL.test(value)) {
      findings.push({ file, declaration, problem: 'colour literal (use a --tp-color-* token)' });
    }
    if (TOKEN_PROPERTIES.test(property) && LENGTH_LITERAL.test(value)) {
      findings.push({ file, declaration, problem: 'length literal (use a space, font, radius or elevation token)' });
    }
  }
  return findings;
}

function styleSources(dir: string): Array<{ file: string; css: string }> {
  const sources: Array<{ file: string; css: string }> = [];
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) {
      sources.push(...styleSources(path));
    } else if (entry.name.endsWith('.css')) {
      sources.push({ file: relative(SRC, path), css: readFileSync(path, 'utf8') });
    } else if (entry.name.endsWith('.svelte')) {
      const content = readFileSync(path, 'utf8');
      for (const match of content.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)) {
        sources.push({ file: relative(SRC, path), css: match[1]! });
      }
      // Inline style attributes count too.
      for (const match of content.matchAll(/\sstyle="([^"]*)"/g)) {
        sources.push({ file: relative(SRC, path), css: match[1]! });
      }
    }
  }
  return sources;
}

describe('token usage (FR-031)', () => {
  it('finds no literal colours or covered lengths in the app styles', () => {
    const sources = styleSources(SRC);
    expect(sources.length).toBeGreaterThan(0);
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
      .h { font-size: 1.25em; }`;
    expect(scan(css, 'sample').map((f) => f.declaration.split(':')[0])).toEqual([
      'color',
      'background',
      'border-color',
      'padding',
      'margin',
      'border-radius',
      'box-shadow',
      'font-size',
    ]);
  });

  it('allows tokens, zero and keywords', () => {
    const css = `
      .a { color: var(--tp-color-text); padding: var(--tp-space-4) 0; margin: 0 auto; }
      .b { border: 1px solid var(--tp-color-border); max-inline-size: 64rem; }
      .c { background: transparent; color: currentColor; }`;
    expect(scan(css, 'sample')).toEqual([]);
  });
});
