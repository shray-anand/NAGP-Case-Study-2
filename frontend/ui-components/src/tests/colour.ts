// Colour maths for the token tests: WCAG contrast, and OKLab distance with and without simulated
// colour-vision deficiency (FR-016, R9).
import {
  CHANNEL_MAX,
  CONTRAST_FLARE,
  HEX,
  LUMINANCE_WEIGHTS,
  OKLAB_LAB,
  OKLAB_LMS,
  OKLAB_SCALE,
  SRGB,
} from './constants';
import type { LinearRgb, Matrix3 } from './types';

/** `#rrggbb` (or `#rgb`) as linear-light RGB. Throws for anything else. */
export function linearRgb(value: string): LinearRgb {
  const hex = value.replace('#', '');
  const full = hex.length === HEX.channels.length ? [...hex].map((c) => c + c).join('') : hex;
  if (!/^[0-9a-f]{6}$/i.test(full)) {
    throw new Error(`Colour tokens must be #rgb or #rrggbb, got "${value}"`);
  }
  const [r, g, b] = HEX.channels.map((i) => {
    const c = parseInt(full.slice(i, i + HEX.digits), HEX.radix) / CHANNEL_MAX;
    return c <= SRGB.threshold ? c / SRGB.slope : ((c + SRGB.offset) / SRGB.scale) ** SRGB.exponent;
  }) as [number, number, number];
  return [r, g, b];
}

/** WCAG relative luminance. */
export function luminance(value: string): number {
  const rgb = linearRgb(value);
  return rgb.reduce((sum, channel, i) => sum + channel * LUMINANCE_WEIGHTS[i]!, 0);
}

/** The WCAG contrast ratio of two colours, in either order. */
export function contrast(a: string, b: string): number {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x) as [number, number];
  return (light + CONTRAST_FLARE) / (dark + CONTRAST_FLARE);
}

/** `matrix` applied to `vector`. */
export function multiply(matrix: Matrix3, vector: LinearRgb): LinearRgb {
  const [r0, r1, r2] = matrix.map((row) => row[0] * vector[0] + row[1] * vector[1] + row[2] * vector[2]) as [
    number,
    number,
    number,
  ];
  return [r0, r1, r2];
}

/** The OKLab distance (×100) between two linear colours. */
export function oklabDistance(a: LinearRgb, b: LinearRgb): number {
  const lab = (rgb: LinearRgb): LinearRgb => {
    const [l, m, s] = multiply(OKLAB_LMS, rgb).map(Math.cbrt) as [number, number, number];
    return multiply(OKLAB_LAB, [l, m, s]);
  };
  const [x, y] = [lab(a), lab(b)];
  return OKLAB_SCALE * Math.hypot(x[0] - y[0], x[1] - y[1], x[2] - y[2]);
}

/** The smallest OKLab distance between any two of `colours`, seen through `deficiency` when given. */
export function leastSeparation(colours: readonly string[], deficiency?: Matrix3): number {
  const seen = colours.map((colour) => (deficiency ? multiply(deficiency, linearRgb(colour)) : linearRgb(colour)));
  let least = Number.POSITIVE_INFINITY;
  seen.forEach((a, i) => seen.slice(i + 1).forEach((b) => (least = Math.min(least, oklabDistance(a, b)))));
  return least;
}
