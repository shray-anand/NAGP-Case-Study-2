// The analytics pages' fixed values (specs/006-insights-manager-view data-model.md section 14): the
// range presets and the limits the Insight service accepts.
import type { AnalyticsRange, PresetRange } from './types.ts';

export { PERCENT, UUID } from '#lib/core/constants.ts';

/** The range choices, in the order the page offers them. */
export const ANALYTICS_RANGES: readonly AnalyticsRange[] = ['7', '30', '90', 'custom'];

/** The presets, which derive their dates from today. */
export const PRESET_RANGES: readonly PresetRange[] = ['7', '30', '90'];

/** The range a page starts with: the last 30 days. */
export const DEFAULT_ANALYTICS_RANGE: PresetRange = '30';

/** How far back analytics go, in days. */
export const ANALYTICS_MAX_DAYS_BACK = 365;

/** The longest range the service accepts, both ends counted. */
export const ANALYTICS_MAX_RANGE_DAYS = 90;
