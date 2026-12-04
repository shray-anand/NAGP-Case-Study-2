<svelte:head>
  <title>Administration · TeamPulse</title>
</svelte:head>

<h1>Administration</h1>

<ul class="areas">
  <li>
    <a href="/admin/teams">Teams</a>
    <p>Create teams and see how many active members each has.</p>
  </li>
  <li>
    <a href="/admin/challenges">Challenges</a>
    <p>Create time-boxed team challenges, and delete those nobody has joined yet.</p>
  </li>
  <li>
    <a href="/admin/users">Users</a>
    <p>Find accounts, change roles and managed teams, and deactivate or reactivate accounts.</p>
  </li>
</ul>

<p class="note">
  Role and status changes apply at the user's next sign-in, within 60 minutes. Sessions issued
  before a change keep working until they expire.
</p>

<style>
  h1 {
    margin: 0 0 var(--tp-space-6);
    font-size: var(--tp-font-size-xl);
  }

  .areas {
    display: grid;
    gap: var(--tp-space-4);
    margin: 0 0 var(--tp-space-6);
    padding: 0;
    list-style: none;
  }

  .areas li {
    padding: var(--tp-space-4) var(--tp-space-6);
    background: var(--tp-color-surface-raised);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
  }

  .areas a {
    color: var(--tp-color-primary);
    font-size: var(--tp-font-size-lg);
    font-weight: var(--tp-font-weight-bold);
  }

  .areas p {
    margin: var(--tp-space-1) 0 0;
    color: var(--tp-color-text-muted);
  }

  .note {
    color: var(--tp-color-text-muted);
  }
</style>
