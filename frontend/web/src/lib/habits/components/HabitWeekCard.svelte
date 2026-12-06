<!--
  One of the member's habits with its streak and week ribbon (FR-009), on the dashboard and the
  habit list. The page's DayLogger performs each log; this component only wires the events. A habit
  that isn't active gets a read-only ribbon (FR-011).
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import type { HabitWeekCardProps } from '../types.ts';

  let { habit, days, streak, streakState, logger, showDescription = false }: HabitWeekCardProps = $props();
</script>

<tp-habit-card
  heading={habit.name}
  activity-type={activityTypeLabel(habit.activityType)}
  visibility={habit.visibility}
  status={habit.status}
  href="/habits/{habit.id}"
>
  <tp-streak slot="streak" state={streakState} current={streak.currentStreak} longest={streak.longestStreak}
  ></tp-streak>
  {#if showDescription && habit.description}
    <span slot="description">{habit.description}</span>
  {/if}
  {#if days}
    <tp-week-ribbon
      label={habit.name}
      {days}
      readOnly={habit.status !== 'active'}
      pendingDay={logger.pendingDay}
      message={logger.message}
      canRetry={logger.canRetry}
      ontpLog={(event) => logger.log(event.detail.day, event.detail.status)}
      ontpRetry={() => logger.retry()}
    ></tp-week-ribbon>
  {/if}
</tp-habit-card>
