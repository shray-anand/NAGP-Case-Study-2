<svelte:head>
  <title>TeamPulse</title>
</svelte:head>

<section class="intro">
  <h1>Welcome to TeamPulse</h1>
  <p>Build healthy habits and take on team challenges together. Your personal data stays yours: managers only ever see team-level trends.</p>
</section>

<section class="card" aria-labelledby="goal-heading">
  <tp-progress-ring value={0} label="Weekly goal progress" size="md"></tp-progress-ring>
  <div>
    <h2 id="goal-heading">Weekly goal</h2>
    <p>No activities logged yet. Habits and activity tracking arrive in the next release.</p>
  </div>
</section>

<style>
  .intro h1 {
    margin: 0 0 var(--tp-space-2);
    font-size: var(--tp-font-size-xl);
  }

  .intro p {
    margin: 0 0 var(--tp-space-8);
    color: var(--tp-color-text-muted);
  }

  .card {
    display: flex;
    align-items: center;
    gap: var(--tp-space-6);
    padding: var(--tp-space-6);
    background: var(--tp-color-surface-raised);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
    box-shadow: var(--tp-elevation-1);
  }

  .card h2 {
    margin: 0 0 var(--tp-space-1);
    font-size: var(--tp-font-size-lg);
  }

  .card p {
    margin: 0;
    color: var(--tp-color-text-muted);
  }
</style>
