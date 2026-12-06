// tp-habit-card behaviour (specs/003-habits-activity-logging contracts/ui-components.md).
import { describe, expect, h, it, render } from '@stencil/vitest';
import { SPEC_TEXT } from '../../tests/constants';
import type { HabitCardSpecProps } from '../../tests/types';

async function card(props: HabitCardSpecProps, children: unknown[] = []): Promise<HTMLElement> {
  const { root } = await render(
    <tp-habit-card heading={SPEC_TEXT.habitName} activityType={SPEC_TEXT.hydration} {...props}>
      {children}
    </tp-habit-card>,
  );
  return root as HTMLElement;
}

const shadow = (el: HTMLElement) => el.shadowRoot!;

describe('tp-habit-card heading', () => {
  it('renders the name as text, never as HTML', async () => {
    const el = await card({ heading: '<img src=x onerror=alert(1)>' });
    const heading = shadow(el).querySelector('.heading')!;
    expect(heading.textContent).toBe('<img src=x onerror=alert(1)>');
    expect(heading.querySelector('img')).toBeNull();
  });

  it('links the heading when href is set', async () => {
    const el = await card({ href: '/habits/123' });
    const link = shadow(el).querySelector('.heading a');
    expect(link?.getAttribute('href')).toBe('/habits/123');
    expect(link?.textContent).toBe('Drink water');
  });

  it('has no link without href', async () => {
    const el = await card({});
    expect(shadow(el).querySelector('.heading a')).toBeNull();
    expect(shadow(el).querySelector('.heading')?.textContent).toBe('Drink water');
  });
});

describe('tp-habit-card meta', () => {
  it('shows the activity type label', async () => {
    const el = await card({ activityType: 'Mindfulness' });
    expect(shadow(el).querySelector('.type')?.textContent).toBe('Mindfulness');
  });

  it.each([
    ['private', 'Private'],
    ['team-shared', 'Shared with team'],
  ] as const)('shows visibility %s as "%s"', async (visibility, text) => {
    const el = await card({ visibility });
    expect(shadow(el).querySelector('.visibility')?.textContent).toBe(text);
  });

  it('defaults to private and active', async () => {
    const el = await card({});
    expect(shadow(el).querySelector('.visibility')?.textContent).toBe('Private');
    expect((shadow(el).querySelector('tp-status-badge') as HTMLElement & { status: string }).status).toBe('active');
  });

  it.each(['active', 'completed', 'archived'] as const)('renders status %s through tp-status-badge', async (status) => {
    const el = await card({ status });
    const badge = shadow(el).querySelector('tp-status-badge') as HTMLElement & { status: string };
    expect(badge.status).toBe(status);
  });

  it('exposes the card, heading and meta parts', async () => {
    const el = await card({});
    expect(shadow(el).querySelector('[part="card"]')).not.toBeNull();
    expect(shadow(el).querySelector('[part="heading"]')).not.toBeNull();
    expect(shadow(el).querySelector('[part="meta"]')).not.toBeNull();
  });
});

describe('tp-habit-card slots', () => {
  it('has a default slot for actions and a description slot', async () => {
    const el = await card({}, [
      <button type="button">{SPEC_TEXT.done}</button>,
      <p slot="description">{SPEC_TEXT.description}</p>,
    ]);
    const slots = [...shadow(el).querySelectorAll('slot')];
    expect(slots.map((s) => s.getAttribute('name'))).toEqual(['streak', 'description', null]);
    expect(el.querySelector('button')?.textContent).toBe('Done');
    expect(el.querySelector('[slot="description"]')?.textContent).toBe('Eight glasses');
  });

  // specs/004-event-pipeline-streaks contracts/ui-components.md: between the meta line and the description.
  it('puts the streak slot between the meta line and the description', async () => {
    const el = await card({});
    const order = [...shadow(el).querySelector('.card')!.children].map((child) => child.className);
    expect(order).toEqual(['top', 'meta', 'streak', 'description', 'actions']);
  });

  it('renders a tp-streak in the streak slot', async () => {
    const el = await card({}, [<tp-streak slot="streak" current={3} longest={5} />]);
    const wrapper = shadow(el).querySelector('.streak')!;
    expect(wrapper.hasAttribute('hidden')).toBe(false);
    expect(wrapper.querySelector('slot')?.getAttribute('name')).toBe('streak');
    expect(el.querySelector('[slot="streak"]')?.tagName.toLowerCase()).toBe('tp-streak');
  });

  it('collapses the streak slot when it is empty', async () => {
    const el = await card({}, [<p slot="description">{SPEC_TEXT.description}</p>]);
    expect(shadow(el).querySelector('.streak')!.hasAttribute('hidden')).toBe(true);
  });
});
