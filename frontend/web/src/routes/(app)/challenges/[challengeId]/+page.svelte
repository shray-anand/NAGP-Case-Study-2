<script lang="ts">
  import { onDestroy } from 'svelte';
  import { page } from '$app/state';
  import {
    ApiProblem,
    GENERIC_ERROR,
    challengeApi,
    type Challenge,
    type ChallengeStatus,
    type Leaderboard,
    type Progress,
  } from '#lib/api/client.ts';
  import { activityTypeLabel } from '#lib/activity-types.ts';
  import { dayCount, leaderboardRows, noProgress, progressText, watchProgress, type LeaderboardRow } from '#lib/challenges.ts';
  import { localToday } from '#lib/dates.ts';
  import { allOwnHabits } from '#lib/habits.ts';
  import { session } from '#lib/session.svelte.ts';
  import { allTeams, type TeamRef } from '#lib/teams.ts';

  // One challenge (specs/005-challenges-leaderboards-badges US2, US3, contracts/web-routes.md,
  // data-model.md section 18 AppChallengeState): the details, joining, the member's own progress and
  // the team leaderboard. Progress and standings come from the progress store: a failure there marks
  // only that area unavailable (FR-029), and they trail a join or a log by a few seconds (FR-027).
  const JOIN_CLOSED = 'The target can no longer be reached in the days left.';
  const STATUS_LABELS: Record<ChallengeStatus, string> = { upcoming: 'Upcoming', active: 'Active', ended: 'Ended' };

  const challengeId = $derived(page.params.challengeId ?? '');
  const today = localToday();

  let challenge = $state<Challenge | null>(null);
  let notFound = $state(false);
  let loadError = $state<string | null>(null);

  let joining = $state(false);
  let joinMessage = $state<string | null>(null);

  let progress = $state<Progress | null>(null);
  let progressState = $state<'loading' | 'ready' | 'unavailable'>('loading');

  let leaderboard = $state<Leaderboard | null>(null);
  let rows = $state<LeaderboardRow[]>([]);
  let leaderboardState = $state<'loading' | 'ready' | 'unavailable'>('loading');

  /** Whether the member has an active habit of the challenge's type; null until known. */
  let hasHabitOfType = $state<boolean | null>(null);

  /** The progress watch after a join: aborted by leaving the page or loading another challenge. */
  let watch: AbortController | null = null;
  let teams: Promise<TeamRef[]> | null = null;

  /** "an exercise habit", "a sleep habit". */
  const habitKind = $derived.by(() => {
    const label = challenge ? activityTypeLabel(challenge.activityType).toLowerCase() : '';
    return `${/^[aeiou]/.test(label) ? 'an' : 'a'} ${label} habit`;
  });

  const progressDetail = $derived.by(() => {
    if (!challenge || !progress) {
      return '';
    }
    const left = challenge.target - progress.countedDays;
    return left <= 0 ? 'Target reached' : `${dayCount(left)} to go`;
  });

  $effect(() => {
    void load(challengeId);
  });

  onDestroy(stopWatch);

  function stopWatch() {
    watch?.abort();
    watch = null;
  }

  async function load(id: string) {
    stopWatch();
    notFound = false;
    loadError = null;
    joinMessage = null;
    hasHabitOfType = null;
    progress = null;
    progressState = 'loading';
    leaderboardState = 'loading';
    try {
      challenge = await challengeApi.get(id, today);
    } catch (error) {
      challenge = null;
      if (error instanceof ApiProblem && error.status === 404) {
        notFound = true;
      } else {
        loadError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
      return;
    }
    const loaded = challenge;
    await Promise.all([
      loadLeaderboard(id),
      loadHabitHint(loaded),
      loaded.joined ? loadProgress(id) : Promise.resolve(),
    ]);
  }

  async function loadProgress(id: string) {
    progressState = 'loading';
    try {
      const value = await challengeApi.getProgress(id);
      if (id === challenge?.id) {
        progress = value;
        progressState = 'ready';
      }
    } catch {
      if (id === challenge?.id) {
        progressState = 'unavailable';
      }
    }
  }

  async function loadLeaderboard(id: string) {
    teams ??= allTeams().catch(() => []);
    try {
      const [board, teamList] = await Promise.all([challengeApi.getLeaderboard(id, today), teams]);
      if (id === challenge?.id) {
        leaderboard = board;
        rows = leaderboardRows(board, teamList);
        leaderboardState = 'ready';
      }
    } catch {
      if (id === challenge?.id) {
        leaderboardState = 'unavailable';
      }
    }
  }

  async function loadHabitHint(loaded: Challenge) {
    try {
      const habits = await allOwnHabits(['active']);
      if (loaded.id === challenge?.id) {
        hasHabitOfType = habits.some((habit) => habit.activityType === loaded.activityType);
      }
    } catch {
      // No hint when the habits can't be read: it is only a suggestion.
    }
  }

  async function join() {
    const current = challenge;
    if (!current || joining) {
      return;
    }
    joining = true;
    joinMessage = null;
    try {
      await challengeApi.join(current.id, today);
      challenge = { ...current, joined: true, canJoin: false };
      await loadProgress(current.id);
      void refreshProgress(current.id);
    } catch (error) {
      if (error instanceof ApiProblem && error.status === 409) {
        challenge = { ...current, canJoin: false };
        joinMessage = error.detail;
      } else if (error instanceof ApiProblem && error.status === 404) {
        challenge = null;
        notFound = true;
      } else {
        joinMessage = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    } finally {
      joining = false;
    }
  }

  // The join is processed in a few seconds: re-read the progress until it changes, then re-read the
  // leaderboard once (research R15).
  async function refreshProgress(id: string) {
    stopWatch();
    const current = new AbortController();
    watch = current;
    const previous = progress ?? noProgress(id);
    const next = await watchProgress(id, previous, { signal: current.signal });
    if (current.signal.aborted) {
      return;
    }
    watch = null;
    if (next.countedDays !== previous.countedDays || next.percentComplete !== previous.percentComplete) {
      progress = next;
      progressState = 'ready';
      void loadLeaderboard(id);
    }
  }
</script>

<svelte:head>
  <title>{challenge ? `${challenge.name} · Challenges` : 'Challenge'} · TeamPulse</title>
</svelte:head>

<p class="crumbs"><a href="/challenges">Challenges</a>{#if challenge} / {challenge.name}{/if}</p>

{#if notFound}
  <h1>Challenge not found</h1>
  <p>This challenge doesn't exist or has been deleted. <a href="/challenges">See all challenges</a>.</p>
{:else if loadError}
  <p class="error" role="alert">{loadError}</p>
{:else if !challenge}
  <p>Loading…</p>
{:else}
  <div class="title">
    <h1>{challenge.name}</h1>
    <span class="status {challenge.status}">{STATUS_LABELS[challenge.status]}</span>
  </div>
  {#if challenge.description}
    <p class="description">{challenge.description}</p>
  {/if}

  <dl class="details">
    <dt>Activity type</dt>
    <dd>{activityTypeLabel(challenge.activityType)}</dd>
    <dt>Dates</dt>
    <dd>{challenge.startDate} to {challenge.endDate}</dd>
    <dt>Target</dt>
    <dd>{dayCount(challenge.target)} marked as done</dd>
    <dt>Last day to join</dt>
    <dd>{challenge.lastDayToJoin}</dd>
  </dl>

  <section class="join" aria-label="Taking part">
    {#if challenge.joined}
      <p class="joined" role="status">You're taking part</p>
    {:else if challenge.canJoin}
      <button type="button" onclick={join} disabled={joining}>{joining ? 'Joining…' : 'Join challenge'}</button>
      {#if joinMessage}
        <p class="error" role="alert">{joinMessage}</p>
      {/if}
    {:else}
      <p class="closed">{joinMessage ?? JOIN_CLOSED}</p>
    {/if}
    {#if hasHabitOfType === false}
      <p class="hint">
        No habit of yours counts toward this yet.
        <a href="/habits/new?activityType={challenge.activityType}">Create {habitKind}</a>
      </p>
    {/if}
  </section>

  <div class="panels">
    {#if challenge.joined}
      <tp-progress-card
        heading="Your progress"
        value={progress?.percentComplete ?? 0}
        value-text={progressText(progress ?? noProgress(challenge.id), challenge.target)}
        detail={progressDetail}
        state={progressState}
      ></tp-progress-card>
    {/if}
    <tp-leaderboard
      rows={rows}
      own-team-id={session.teamId}
      results={leaderboard?.results ?? 'live'}
      final-on={leaderboard?.finalOn}
      state={leaderboardState}
    ></tp-leaderboard>
  </div>
{/if}

<style>
  .crumbs {
    margin: 0 0 var(--tp-space-2);
    color: var(--tp-color-text-muted);
  }

  a {
    color: var(--tp-color-primary);
  }

  .title {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--tp-space-3);
  }

  h1 {
    margin: 0;
    font-size: var(--tp-font-size-xl);
    overflow-wrap: anywhere;
  }

  .status {
    padding: 0 var(--tp-space-2);
    border-radius: var(--tp-radius-full);
    background: var(--tp-color-status-unlogged);
    color: var(--tp-color-status-unlogged-text);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-bold);
  }

  .status.active {
    background: var(--tp-color-status-active);
    color: var(--tp-color-status-active-text);
  }

  .status.ended {
    background: var(--tp-color-status-archived);
    color: var(--tp-color-status-archived-text);
  }

  .description {
    margin: var(--tp-space-2) 0 0;
    color: var(--tp-color-text-muted);
  }

  .details {
    display: grid;
    grid-template-columns: max-content 1fr;
    gap: var(--tp-space-1) var(--tp-space-6);
    margin: var(--tp-space-6) 0;
  }

  dt {
    color: var(--tp-color-text-muted);
  }

  dd {
    margin: 0;
    font-weight: var(--tp-font-weight-bold);
  }

  .join {
    display: grid;
    gap: var(--tp-space-2);
    margin-block-end: var(--tp-space-6);
  }

  .join p {
    margin: 0;
  }

  .joined {
    color: var(--tp-color-success);
    font-weight: var(--tp-font-weight-bold);
  }

  .closed,
  .hint {
    color: var(--tp-color-text-muted);
  }

  button {
    justify-self: start;
    padding: var(--tp-space-2) var(--tp-space-4);
    border: 1px solid var(--tp-color-primary);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-primary);
    color: var(--tp-color-on-primary);
    font: inherit;
    font-weight: var(--tp-font-weight-bold);
    cursor: pointer;
  }

  button:disabled {
    opacity: 0.6;
    cursor: default;
  }

  .panels {
    display: grid;
    gap: var(--tp-space-6);
  }

  .error {
    color: var(--tp-color-danger);
    font-weight: var(--tp-font-weight-bold);
  }
</style>
