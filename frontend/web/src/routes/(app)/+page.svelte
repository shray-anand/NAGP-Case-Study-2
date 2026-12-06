<!--
  The dashboard (FR-008, FR-009): today's date and check-in count, each active habit with its streak
  and week ribbon, the joined challenges and the member's account. DashboardState holds every load,
  log and watch; this page only composes.
-->
<script lang="ts">
  import { onDestroy, onMount } from 'svelte';
  import { noProgress } from '#lib/challenges/watch.ts';
  import { loadState } from '#lib/core/area.svelte.ts';
  import { longDayLabel } from '#lib/core/dates.ts';
  import HabitWeekCard from '#lib/habits/components/HabitWeekCard.svelte';
  import { accountMessages as a } from '#lib/messages/auth.ts';
  import { challengeMessages as c } from '#lib/messages/challenges.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import { DashboardState } from '#lib/pages/dashboard-state.svelte.ts';
  import { session } from '#lib/session/session.svelte.ts';

  const dashboard = new DashboardState();
  onMount(() => dashboard.start());
  onDestroy(() => dashboard.dispose());

  const habits = $derived(dashboard.week.value?.habits ?? []);
  const lead = $derived(habits.length > 0 ? m.loggedToday(dashboard.todayEntries.length, habits.length) : null);
  const account = $derived(dashboard.account.value);
</script>

<svelte:head>
  <title>{commonMessages.appName}</title>
</svelte:head>

<div class="tp-stack">
  <tp-page-header heading={longDayLabel(dashboard.today)} {lead}>
    <tp-progress-ring slot="actions" value={dashboard.donePercent} label={m.doneTodayRing} size="md"></tp-progress-ring>
  </tp-page-header>

  <tp-section
    heading={m.habitsHeading}
    state={dashboard.week.state}
    unavailableText={dashboard.week.message ?? undefined}
  >
    <ul class="cards" aria-label={m.habitsList}>
      {#each habits as habit (habit.id)}
        <li>
          <HabitWeekCard
            {habit}
            days={dashboard.ribbon(habit)}
            streak={dashboard.streaks.get(habit.id)}
            streakState={loadState(dashboard.streaks.area.state)}
            logger={dashboard.logger(habit.id)}
          />
        </li>
      {/each}
    </ul>
    <tp-empty-state slot="empty" message={m.noHabits}>
      <a slot="action" href="/habits/new">{m.createFirstHabit}</a>
    </tp-empty-state>
  </tp-section>

  <tp-section
    heading={c.heading}
    state={dashboard.challenges.area.state}
    loadingText={c.loading}
    unavailableText={c.unavailable}
  >
    <ul class="cards" aria-label={c.yourChallenges}>
      {#each dashboard.challenges.area.value ?? [] as card (card.challenge.id)}
        <li>
          <tp-progress-card
            heading={card.challenge.name}
            href="/challenges/{card.challenge.id}"
            value={card.progress.value?.percentComplete ?? 0}
            value-text={c.progressText(card.progress.value ?? noProgress(card.challenge.id), card.challenge.target)}
            detail={dashboard.challenges.standingLine(card, session.teamId)}
            state={loadState(card.progress.state)}
          ></tp-progress-card>
        </li>
      {/each}
    </ul>
    <tp-empty-state slot="empty" message={c.noneJoined}>
      <a slot="action" href="/challenges">{c.findChallenge}</a>
    </tp-empty-state>
  </tp-section>

  <tp-section
    heading={a.heading}
    state={dashboard.account.state}
    unavailableText={dashboard.account.message ?? undefined}
  >
    {#if account}
      <dl>
        <dt>{a.displayName}</dt>
        <dd>{account.displayName}</dd>
        <dt>{a.email}</dt>
        <dd>{account.email}</dd>
        <dt>{a.role}</dt>
        <dd>{account.role}</dd>
        <dt>{a.team}</dt>
        <dd>{account.team.name}</dd>
        {#if account.managedTeam}
          <dt>{a.manages}</dt>
          <dd>{account.managedTeam.name}</dd>
        {/if}
      </dl>
    {/if}
    <p class="note">{a.privacy}</p>
  </tp-section>
</div>

<style>
  .cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(18rem, 1fr));
    gap: var(--tp-space-4);
    margin: 0;
    padding: 0;
    list-style: none;
  }

  dl {
    display: grid;
    grid-template-columns: max-content 1fr;
    gap: var(--tp-space-2) var(--tp-space-6);
    margin: 0 0 var(--tp-space-4);
  }

  dt,
  .note {
    color: var(--tp-color-text-muted);
  }

  dd {
    margin: 0;
    font-weight: var(--tp-font-weight-medium);
  }
</style>
