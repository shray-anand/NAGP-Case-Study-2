// tp-badge behaviour (specs/005-challenges-leaderboards-badges contracts/ui-components.md).
import { describe, expect, h, it, render } from '@stencil/vitest';

async function badge(props: { name?: string; description?: string; earnedOn?: string }) {
  const { root } = await render(
    <tp-badge
      name={props.name ?? 'First step'}
      description={props.description ?? 'Mark any habit as done.'}
      earnedOn={props.earnedOn}
    />,
  );
  return (root as HTMLElement).shadowRoot!;
}

const formatted = (date: string) =>
  new Date(`${date}T00:00:00Z`).toLocaleDateString(undefined, {
    day: 'numeric',
    month: 'long',
    year: 'numeric',
    timeZone: 'UTC',
  });

describe('tp-badge', () => {
  it('shows an earned badge with its date in the browser locale', async () => {
    const shadow = await badge({ earnedOn: '2026-12-03' });
    const article = shadow.querySelector('article')!;
    expect(article.classList.contains('earned')).toBe(true);
    expect(shadow.querySelector('[part="name"]')?.textContent).toBe('First step');
    expect(shadow.querySelector('[part="status"]')?.textContent).toBe(`Earned ${formatted('2026-12-03')}`);
    expect(shadow.querySelector('[part="description"]')?.textContent).toBe('Mark any habit as done.');
  });

  it('shows a badge not earned yet in words, not only colour', async () => {
    const shadow = await badge({});
    expect(shadow.querySelector('article')?.classList.contains('locked')).toBe(true);
    expect(shadow.querySelector('[part="status"]')?.textContent).toBe('Not earned yet');
    expect(shadow.querySelector('[part="description"]')?.textContent).toBe('Mark any habit as done.');
  });

  it('treats an empty date as not earned', async () => {
    const shadow = await badge({ earnedOn: '' });
    expect(shadow.querySelector('[part="status"]')?.textContent).toBe('Not earned yet');
  });

  it('is an article headed by the name', async () => {
    const shadow = await badge({});
    const article = shadow.querySelector('article')!;
    expect(article.getAttribute('part')).toBe('badge');
    const heading = article.querySelector('h3');
    expect(heading?.textContent).toBe('First step');
    expect(heading?.getAttribute('part')).toBe('name');
  });

  it('renders the name and description as text, never as HTML', async () => {
    const shadow = await badge({ name: '<i>x</i>', description: '<img src=x>' });
    expect(shadow.querySelector('i')).toBeNull();
    expect(shadow.querySelector('img')).toBeNull();
  });
});
