// The app registers the component library once, in its client init hook (research R13).
import { describe, expect, it } from 'vitest';
import { init } from '../hooks.client.ts';

describe('component registration', () => {
  it('defines tp-progress-ring after the init hook runs', async () => {
    expect(customElements.get('tp-progress-ring')).toBeUndefined();

    await init();

    expect(customElements.get('tp-progress-ring')).toBeDefined();
    expect(customElements.get('tp-streak')).toBeDefined();
  });
});
