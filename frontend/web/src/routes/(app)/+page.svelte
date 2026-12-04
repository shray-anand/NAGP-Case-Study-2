<script lang="ts">
  import { onDestroy, onMount } from 'svelte';
  import {
    ApiProblem,
    GENERIC_ERROR,
    challengeApi,
    identityApi,
    trackingApi,
    type Account,
    type ActivityEntry,
    type Challenge,
    type Habit,
    type Progress,
    type Streak,
  } from '#lib/api/client.ts';
  import { activityTypeLabel } from '#lib/activity-types.ts';
  import { leaderboardRows, noProgress, ownTeamLine, progressText, watchProgress, type LeaderboardRow } from '#lib/challenges.ts';
  import DayLogControls from '#lib/components/DayLogControls.svelte';
  import { localToday } from '#lib/dates.ts';
  import { allOwnHabits } from '#lib/habits.ts';
  import { session } from '#lib/session.svelte.ts';
  import { loadStreaks, noStreak, watchStreak } from '#lib/streaks.ts';
  import { allTeams, type TeamRef } from '#lib/teams.ts';

  let account = $state<Account | null>(null);
  let accountError = $state<string | null>(null);

  // "Today" (specs/003-habits-activity-logging FR-029, data-model.md section 9 AppHabitState).
  const today = localToday();
  let active = $state<Habit[] | null>(null);
  let todayEntries = $state<Record<string, ActivityEntry>>({});
  let todayError = $state<string | null>(null);

  // Streaks (specs/004-event-pipeline-streaks data-model.md section 11 AppStreakState). A failed
  // read marks only the streaks unavailable: the habits and today's controls still work (FR-025).
  let streaks = $state<Map<string, Streak>>(new Map());
  let streaksState = $state<'loading' | 'ready' | 'unavailable'>('loading');
  /** One watch per habit, after a log: aborted by the next log of that habit and on leaving the page. */
  const watches = new Map<string, AbortController>();
  /** Habits logged while the streaks were loading: the list may predate the log, so they are watched once it arrives. */
  const awaitingStreaks = new Set<string>();

  // Challenges (specs/005-challenges-leaderboards-badges data-model.md section 18
  // AppChallengeState.myChallenges): the member's active joined challenges, each with their own
  // progress and their team's standing, loaded after the habits and streaks. A failure marks only
  // this section, or one card, unavailable (FR-029).
  type AreaState = 'loading' | 'ready' | 'unavailable';
  interface ChallengeCard {
    challenge: Challenge;
    progress: Progress | null;
    progressState: AreaState;
    rows: LeaderboardRow[] | null;
    leaderboardState: AreaState;
  }
  let myChallenges = $state<ChallengeCard[]>([]);
  let challengesState = $state<AreaState>('loading');
  /** One progress watch per challenge, after a log of its activity type. */
  const challengeWatches = new Map<string, AbortController>();
  let teams: Promise<TeamRef[]> | null = null;

  // Only today's done entries of habits that are still active count, so the ring never passes 100%.
  const doneActive = $derived(active ? active.filter((habit) => todayEntries[habit.id]?.status === 'done').length : 0);
  const progress = $derived(active && active.length > 0 ? Math.round((100 * doneActive) / active.length) : 0);

  // US5: the caller's own account, read fresh from GET /me (FR-026).
  onMount(async () => {
    try {
      account = await identityApi.me();
      session.setProfile(account);
    } catch (error) {
      // A 401 has already sent the user to sign in.
      accountError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
    }
  });

  onMount(() => {
    void Promise.all([loadToday(), loadStreakMap()]).then(loadChallenges);
  });

  onDestroy(() => {
    for (const watch of watches.values()) {
      watch.abort();
    }
    watches.clear();
    awaitingStreaks.clear();
    for (const watch of challengeWatches.values()) {
      watch.abort();
    }
    challengeWatches.clear();
  });

  const cardOf = (challengeId: string) => myChallenges.find((card) => card.challenge.id === challengeId);

  async function loadChallenges() {
    challengesState = 'loading';
    try {
      const page = await challengeApi.list({ today, status: ['active'], joined: true, pageSize: 100 });
      myChallenges = page.items.map((challenge) => ({ challenge, progress: null, progressState: 'loading', rows: null, leaderboardState: 'loading' }));
      challengesState = 'ready';
    } catch {
      challengesState = 'unavailable';
      return;
    }
    await Promise.all(myChallenges.map((card) => Promise.all([loadCardProgress(card.challenge.id), loadCardStanding(card.challenge.id)])));
  }

  async function loadCardProgress(challengeId: string) {
    try {
      const progress = await challengeApi.getProgress(challengeId);
      const card = cardOf(challengeId);
      if (card) {
        card.progress = progress;
        card.progressState = 'ready';
      }
    } catch {
      const card = cardOf(challengeId);
      if (card) {
        card.progressState = 'unavailable';
      }
    }
  }

  async function loadCardStanding(challengeId: string) {
    teams ??= allTeams().catch(() => []);
    try {
      const [leaderboard, teamList] = await Promise.all([challengeApi.getLeaderboard(challengeId, today), teams]);
      const card = cardOf(challengeId);
      if (card) {
        card.rows = leaderboardRows(leaderboard, teamList);
        card.leaderboardState = 'ready';
      }
    } catch {
      const card = cardOf(challengeId);
      if (card) {
        card.leaderboardState = 'unavailable';
      }
    }
  }

  function standingLine(card: ChallengeCard): string {
    if (card.leaderboardState === 'unavailable') {
      return 'Team standing temporarily unavailable';
    }
    return (card.rows && ownTeamLine(card.rows, session.teamId)) ?? '';
  }

  // A logged day counts toward every active joined challenge of its activity type, a few seconds
  // later: re-read that progress until it changes, then the leaderboard once (FR-027).
  async function refreshChallenge(challengeId: string) {
    const card = cardOf(challengeId);
    if (!card || card.progressState !== 'ready') {
      return;
    }
    challengeWatches.get(challengeId)?.abort();
    const watch = new AbortController();
    challengeWatches.set(challengeId, watch);
    const previous = $state.snapshot(card.progress) ?? noProgress(challengeId);
    const next = await watchProgress(challengeId, previous, { signal: watch.signal });
    if (watch.signal.aborted) {
      return;
    }
    challengeWatches.delete(challengeId);
    if (next.countedDays !== previous.countedDays || next.percentComplete !== previous.percentComplete) {
      const current = cardOf(challengeId);
      if (current) {
        current.progress = next;
        current.progressState = 'ready';
      }
      void loadCardStanding(challengeId);
    }
  }

  async function loadToday() {
    todayError = null;
    try {
      const [habits, entries] = await Promise.all([
        allOwnHabits(['active']),
        trackingApi.listEntries({ from: today, to: today, pageSize: 100 }),
      ]);
      active = habits;
      todayEntries = Object.fromEntries(entries.items.map((entry) => [entry.habitId, entry]));
    } catch (error) {
      todayError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
    }
  }

  async function loadStreakMap() {
    streaksState = 'loading';
    try {
      streaks = await loadStreaks(today);
      streaksState = 'ready';
    } catch {
      streaksState = 'unavailable';
    }
    const awaiting = [...awaitingStreaks];
    awaitingStreaks.clear();
    if (streaksState === 'ready') {
      for (const habitId of awaiting) {
        void refreshStreak(habitId, true);
      }
    }
  }

  function logged(entry: ActivityEntry) {
    todayEntries[entry.habitId] = entry;
    void refreshStreak(entry.habitId);
    for (const card of myChallenges) {
      if (card.challenge.activityType === entry.activityType) {
        void refreshChallenge(card.challenge.id);
      }
    }
  }

  // The streak trails the log by a few seconds: re-read it until it changes (clarification Q4).
  // When the baseline may be out of date (an earlier watch of this habit hadn't seen its change yet,
  // or the list was loading during the log), the first change may not be this log's: the watch then
  // follows every reading until its timeout, so the card ends on the latest value.
  async function refreshStreak(habitId: string, outdatedBaseline = false) {
    if (streaksState === 'loading') {
      awaitingStreaks.add(habitId);
      return;
    }
    if (streaksState !== 'ready') {
      return;
    }
    const running = watches.get(habitId);
    running?.abort();
    const watch = new AbortController();
    watches.set(habitId, watch);
    const show = (value: Streak) => {
      if (!watch.signal.aborted) {
        streaks = new Map(streaks).set(habitId, value);
      }
    };
    const next = await watchStreak(habitId, streaks.get(habitId) ?? noStreak(habitId), today, {
      signal: watch.signal,
      ...(outdatedBaseline || running ? { follow: show } : {}),
    });
    if (watch.signal.aborted) {
      return;
    }
    watches.delete(habitId);
    show(next);
  }
</script>

<svelte:head>
  <title>TeamPulse</title>
</svelte:head>

<section class="intro">
  <h1>Welcome{session.displayName ? `, ${session.displayName}` : ''}</h1>
  <p>
    Signed in as <strong>{session.role}</strong>{#if session.teamName} in <strong>{session.teamName}</strong>{/if}.
    Build healthy habits and take on team challenges together. Your personal data stays yours: managers
    only ever see team-level trends.
  </p>
</section>

<div class="cards">
  <section class="card account" aria-labelledby="account-heading">
    <h2 id="account-heading">Your account</h2>
    {#if account}
      <dl>
        <dt>Display name</dt>
        <dd>{account.displayName}</dd>
        <dt>Email address</dt>
        <dd>{account.email}</dd>
        <dt>Role</dt>
        <dd>{account.role}</dd>
        <dt>Team</dt>
        <dd>{account.team.name}</dd>
        {#if account.managedTeam}
          <dt>Manages</dt>
          <dd>{account.managedTeam.name}</dd>
        {/if}
      </dl>
    {:else if accountError}
      <p class="error" role="alert">{accountError}</p>
    {:else}
      <p>Loading…</p>
    {/if}
  </section>

  <section class="card today" aria-labelledby="today-heading">
    <div class="today-summary">
      <tp-progress-ring value={progress} label="Habits done today" size="md"></tp-progress-ring>
      <div>
        <h2 id="today-heading">Today</h2>
        {#if active && active.length > 0}
          <p>{doneActive} of {active.length} active habits done today.</p>
        {/if}
      </div>
    </div>
    {#if todayError}
      <p class="error" role="alert">{todayError}</p>
    {:else if !active}
      <p>Loading…</p>
    {:else if active.length === 0}
      <p>No habits yet. <a href="/habits/new">Create your first habit</a> and log it here each day.</p>
    {:else}
      <ul class="habits" aria-label="Today's habits">
        {#each active as habit (habit.id)}
          {@const entry = todayEntries[habit.id]}
          {@const streak = streaks.get(habit.id) ?? noStreak(habit.id)}
          <li>
            <tp-habit-card heading={habit.name} activity-type={activityTypeLabel(habit.activityType)} visibility={habit.visibility} status={habit.status} href="/habits/{habit.id}">
              <tp-streak slot="streak" state={streaksState} current={streak.currentStreak} longest={streak.longestStreak}></tp-streak>
              <tp-status-badge status={entry?.status ?? 'unlogged'} label={entry ? undefined : 'Not logged today'}></tp-status-badge>
              <DayLogControls
                habitId={habit.id}
                day={today}
                label="{habit.name}, today"
                current={entry?.status ?? null}
                onlogged={logged}
                onconflict={loadToday}
              />
            </tp-habit-card>
          </li>
        {/each}
      </ul>
    {/if}
  </section>

  <section class="card challenges" aria-labelledby="challenges-heading">
    <h2 id="challenges-heading">Challenges</h2>
    {#if challengesState === 'loading'}
      <p>Loading challenges…</p>
    {:else if challengesState === 'unavailable'}
      <p>Challenges temporarily unavailable</p>
    {:else if myChallenges.length === 0}
      <p>You haven't joined a challenge yet. <a href="/challenges">Find a challenge</a></p>
    {:else}
      <ul class="challenge-cards" aria-label="Your challenges">
        {#each myChallenges as card (card.challenge.id)}
          <li>
            <tp-progress-card
              heading={card.challenge.name}
              href="/challenges/{card.challenge.id}"
              value={card.progress?.percentComplete ?? 0}
              value-text={progressText(card.progress ?? noProgress(card.challenge.id), card.challenge.target)}
              detail={standingLine(card)}
              state={card.progressState}
            ></tp-progress-card>
          </li>
        {/each}
      </ul>
    {/if}
  </section>
</div>

<style>
  .intro h1 {
    margin: 0 0 var(--tp-space-2);
    font-size: var(--tp-font-size-xl);
  }

  .intro p {
    margin: 0 0 var(--tp-space-8);
    color: var(--tp-color-text-muted);
  }

  .cards {
    display: grid;
    gap: var(--tp-space-6);
  }

  .card {
    padding: var(--tp-space-6);
    background: var(--tp-color-surface-raised);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
    box-shadow: var(--tp-elevation-1);
  }

  .today-summary {
    display: flex;
    align-items: center;
    gap: var(--tp-space-6);
    margin-block-end: var(--tp-space-4);
  }

  .habits,
  .challenge-cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(18rem, 1fr));
    gap: var(--tp-space-4);
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .card a {
    color: var(--tp-color-primary);
  }

  .card h2 {
    margin: 0 0 var(--tp-space-3);
    font-size: var(--tp-font-size-lg);
  }

  .card p {
    margin: 0;
    color: var(--tp-color-text-muted);
  }

  dl {
    display: grid;
    grid-template-columns: max-content 1fr;
    gap: var(--tp-space-2) var(--tp-space-6);
    margin: 0;
  }

  dt {
    color: var(--tp-color-text-muted);
  }

  dd {
    margin: 0;
    font-weight: var(--tp-font-weight-bold);
  }

  .error {
    color: var(--tp-color-danger);
  }
</style>
