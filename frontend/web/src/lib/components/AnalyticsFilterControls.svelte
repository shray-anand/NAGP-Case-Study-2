<script lang="ts">
  // The analytics filters (specs/006-insights-manager-view contracts/web-routes.md "Filters",
  // data-model.md section 14): activity type, and a range preset or two custom dates. The custom dates
  // stay within what the service accepts: from today − 365 to today, in order, at most 90 days apart.
  // Moving one end past those limits moves the other with it, so the app never sends a range the
  // service would refuse.
  import type { ActivityType } from '#lib/api/client.ts';
  import { ACTIVITY_TYPE_LABELS, ACTIVITY_TYPES, isActivityType } from '#lib/activity-types.ts';
  import { addDays, isIsoDate } from '#lib/dates.ts';
  import {
    ANALYTICS_MAX_DAYS_BACK,
    ANALYTICS_MAX_RANGE_DAYS,
    ANALYTICS_RANGES,
    presetRange,
    type AnalyticsFilters,
    type AnalyticsRange,
  } from '#lib/url-filters.ts';

  interface Props {
    filters: AnalyticsFilters;
    /** The device's local date, YYYY-MM-DD. */
    today: string;
    /** Prefixes the control IDs, so two forms on one page stay distinct. */
    idPrefix: string;
  }

  let { filters = $bindable(), today, idPrefix }: Props = $props();

  const RANGE_LABELS: Record<AnalyticsRange, string> = {
    '7': 'Last 7 days',
    '30': 'Last 30 days',
    '90': 'Last 90 days',
    custom: 'Custom',
  };

  const earliest = $derived(addDays(today, -ANALYTICS_MAX_DAYS_BACK));
  const span = ANALYTICS_MAX_RANGE_DAYS - 1;

  function clamp(date: string, min: string, max: string): string {
    return date < min ? min : date > max ? max : date;
  }

  function onType(value: string) {
    filters.activityType = isActivityType(value) ? (value as ActivityType) : undefined;
  }

  function onRange(value: string) {
    const range = value as AnalyticsRange;
    filters.range = range;
    if (range !== 'custom') {
      Object.assign(filters, presetRange(range, today));
    }
  }

  function onFrom(value: string) {
    if (!isIsoDate(value)) {
      return;
    }
    const from = clamp(value, earliest, today);
    filters.from = from;
    filters.to = clamp(filters.to, from, addDays(from, span) < today ? addDays(from, span) : today);
  }

  function onTo(value: string) {
    if (!isIsoDate(value)) {
      return;
    }
    const to = clamp(value, earliest, today);
    filters.to = to;
    filters.from = clamp(filters.from, addDays(to, -span) > earliest ? addDays(to, -span) : earliest, to);
  }
</script>

<form class="filters" aria-label="Filter analytics" onsubmit={(e) => e.preventDefault()}>
  <div class="filter">
    <label for="{idPrefix}-type">Activity type</label>
    <select id="{idPrefix}-type" value={filters.activityType ?? ''} onchange={(e) => onType(e.currentTarget.value)}>
      <option value="">All types</option>
      {#each ACTIVITY_TYPES as type (type)}
        <option value={type}>{ACTIVITY_TYPE_LABELS[type]}</option>
      {/each}
    </select>
  </div>
  <div class="filter">
    <label for="{idPrefix}-range">Period</label>
    <select id="{idPrefix}-range" value={filters.range} onchange={(e) => onRange(e.currentTarget.value)}>
      {#each ANALYTICS_RANGES as range (range)}
        <option value={range}>{RANGE_LABELS[range]}</option>
      {/each}
    </select>
  </div>
  {#if filters.range === 'custom'}
    <div class="filter">
      <label for="{idPrefix}-from">From</label>
      <input id="{idPrefix}-from" type="date" min={earliest} max={today} value={filters.from} onchange={(e) => onFrom(e.currentTarget.value)} />
    </div>
    <div class="filter">
      <label for="{idPrefix}-to">To</label>
      <input id="{idPrefix}-to" type="date" min={earliest} max={today} value={filters.to} onchange={(e) => onTo(e.currentTarget.value)} />
    </div>
    <p class="hint">Up to {ANALYTICS_MAX_RANGE_DAYS} days, within the last year.</p>
  {/if}
</form>

<style>
  .filters {
    display: flex;
    flex-wrap: wrap;
    align-items: end;
    gap: var(--tp-space-4);
    margin-block-end: var(--tp-space-6);
  }

  .filter {
    display: grid;
    gap: var(--tp-space-1);
  }

  label {
    font-weight: var(--tp-font-weight-bold);
  }

  select,
  input[type='date'] {
    padding: var(--tp-space-1) var(--tp-space-2);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-text);
    font: inherit;
  }

  .hint {
    margin: 0;
    color: var(--tp-color-text-muted);
    font-size: var(--tp-font-size-sm);
  }
</style>
