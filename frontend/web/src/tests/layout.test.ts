// The app shell (US4-3): header, navigation area and main region, plus the not-found page.
import { render, screen } from '@testing-library/svelte';
import { createRawSnippet } from 'svelte';
import { describe, expect, it, vi } from 'vitest';
import Layout from '../routes/+layout.svelte';
import ErrorPage from '../routes/+error.svelte';

vi.mock('$app/state', () => ({
  page: { status: 404, error: { message: 'Not Found' }, url: new URL('http://localhost/does-not-exist') },
}));

describe('root layout', () => {
  it('renders the header with the product name, the navigation and the main region', () => {
    const children = createRawSnippet(() => ({ render: () => '<p>page content</p>' }));
    render(Layout, { props: { children } });

    const header = screen.getByRole('banner');
    expect(header.textContent).toContain('TeamPulse');
    expect(screen.getByRole('navigation', { name: 'Main' })).toBeTruthy();
    expect(screen.getByRole('main').textContent).toContain('page content');
  });
});

describe('error page', () => {
  it('shows the not-found message for a 404', () => {
    render(ErrorPage);

    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Page not found');
    expect(screen.getByRole('link', { name: 'Go to the home page' }).getAttribute('href')).toBe('/');
  });
});
