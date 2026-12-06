<!--
  The analytics filters (specs/006 contracts/web-routes.md "Filters", data-model.md section 14):
  activity type, and a range preset or two custom dates. Moving one date past the service's limits
  moves the other with it, so the app never sends a range the service would refuse.
-->
<script lang="ts">
  import { activityTypeLabel, isActivityType } from '#lib/habits/activity-types.ts';
  import { ACTIVITY_TYPES } from '#lib/habits/constants.ts';
  import { addDays, isIsoDate } from '#lib/core/dates.ts';
  import { analyticsMessages as m } from '#lib/messages/analytics.ts';
  import { ANALYTICS_MAX_DAYS_BACK, ANALYTICS_MAX_RANGE_DAYS, ANALYTICS_RANGES } from '../constants.ts';
  import { presetRange, withFrom, withTo } from '../filters.ts';
  import type { AnalyticsFilterFormProps, AnalyticsRange } from '../types.ts';

  let { filters = $bindable(), today, idPrefix }: AnalyticsFilterFormProps = $props();

  const earliest = $derived(addDays(today, -ANALYTICS_MAX_DAYS_BACK));

  /** Sets the activity type; "All types" clears it. */
  function onType(value: string): void {
    filters.activityType = isActivityType(value) ? value : undefined;
  }

  /** Sets the range; a preset resolves its dates at once. */
  function onRange(value: string): void {
    const range = ANALYTICS_RANGES.find((option) => option === value) ?? filters.range;
    filters.range = range;
    if (range !== 'custom') {
      Object.assign(filters, presetRange(range, today));
    }
  }

  /** Moves one end of the custom range, keeping the range one the service accepts. */
  function onDate(end: 'from' | 'to', value: string): void {
    if (isIsoDate(value)) {
      Object.assign(filters, end === 'from' ? withFrom(filters, value, today) : withTo(filters, value, today));
    }
  }

  /** A range option's label. */
  function rangeLabel(range: AnalyticsRange): string {
    return m.rangeLabels[range];
  }
</script>

<form class="tp-cluster filters" aria-label={m.filterAnalytics} onsubmit={(e) => e.preventDefault()}>
  <tp-form-field label={m.activityType} controlId="{idPrefix}-type">
    <select id="{idPrefix}-type" value={filters.activityType ?? ''} onchange={(e) => onType(e.currentTarget.value)}>
      <option value="">{m.allTypes}</option>
      {#each ACTIVITY_TYPES as type (type)}
        <option value={type}>{activityTypeLabel(type)}</option>
      {/each}
    </select>
  </tp-form-field>
  <tp-form-field label={m.period} controlId="{idPrefix}-range">
    <select id="{idPrefix}-range" value={filters.range} onchange={(e) => onRange(e.currentTarget.value)}>
      {#each ANALYTICS_RANGES as range (range)}
        <option value={range}>{rangeLabel(range)}</option>
      {/each}
    </select>
  </tp-form-field>
  {#if filters.range === 'custom'}
    <tp-form-field label={m.from} controlId="{idPrefix}-from" hint={m.rangeHint(ANALYTICS_MAX_RANGE_DAYS)}>
      <input
        id="{idPrefix}-from"
        type="date"
        min={earliest}
        max={today}
        value={filters.from}
        onchange={(e) => onDate('from', e.currentTarget.value)}
      />
    </tp-form-field>
    <tp-form-field label={m.to} controlId="{idPrefix}-to">
      <input
        id="{idPrefix}-to"
        type="date"
        min={earliest}
        max={today}
        value={filters.to}
        onchange={(e) => onDate('to', e.currentTarget.value)}
      />
    </tp-form-field>
  {/if}
</form>

<style>
  .filters {
    align-items: flex-start;
  }
</style>
