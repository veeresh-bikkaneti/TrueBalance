import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import type { Route } from '../shared/route';

import { resetVaultStatusForTests } from '../shared/vaultStatus';

import { Shell } from './Shell';

const route = (
  path: string,
  label: string,
  order: number,
  section: 'main' | 'setup',
  badge?: Route['badge'],
  extra?: Partial<Route>,
): Route => ({
  path,
  label,
  order,
  section,
  icon: () => null,
  badge,
  ...extra,
  component: () => <h2>{label} screen</h2>,
});

// Handed over out of order on purpose, with gaps so new routes fit between.
// Settings sits after the lock route on purpose: the locked-books redirect must follow the lock flag, not the last setup route.
const routes: Route[] = [
  route('/third', 'Third', 30, 'main'),
  route('/', 'Home', 0, 'main', () => <span className="badge">7</span>),
  route('/first', 'First', 10, 'main'),
  route('/notes', 'Notes', 40, 'main'),
  route('/lock', 'Lock and privacy', 200, 'setup', undefined, { lockScreen: true }),
  route('/books', 'Books', 100, 'setup'),
  route('/settings', 'Settings', 300, 'setup'),
];

const goTo = (hash: string) =>
  act(() => {
    window.location.hash = hash;
    window.dispatchEvent(new HashChangeEvent('hashchange'));
  });

const vaultResponse = (created: boolean, unlocked: boolean) =>
  new Response(JSON.stringify({ created, unlocked }), { status: 200 });

beforeEach(() => {
  resetVaultStatusForTests();
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('offline')));
});

afterEach(() => {
  vi.unstubAllGlobals();
  resetVaultStatusForTests();
  window.location.hash = '';
});

describe('Shell menu', () => {
  it('shows every route in the left menu, with the setup routes under a Setup group label', () => {
    render(<Shell routes={routes} />);

    const nav = screen.getByRole('navigation', { name: 'Menu' });
    for (const label of ['Home', 'First', 'Third', 'Notes', 'Books', 'Lock and privacy', 'Settings']) {
      expect(within(nav).getByRole('link', { name: new RegExp(label) })).toBeTruthy();
    }
    expect(within(nav).getByText('Setup')).toBeTruthy();
    // Main routes come first, setup routes after the group label.
    const labels = within(nav).getAllByRole('link').map((link) => link.textContent);
    expect(labels).toEqual(['Home7', 'First', 'Third', 'Notes', 'Books', 'Lock and privacy', 'Settings']);
  });

  it('marks the current menu item with aria-current="page" on the accent pill', () => {
    render(<Shell routes={routes} />);
    goTo('#/third');

    const nav = screen.getByRole('navigation', { name: 'Menu' });
    const link = within(nav).getByRole('link', { name: /Third/ });
    expect(link.getAttribute('aria-current')).toBe('page');
    expect(link.className).toContain('menu-item');
  });

  it('renders the badge count inside its menu item', () => {
    render(<Shell routes={routes} />);

    const nav = screen.getByRole('navigation', { name: 'Menu' });
    const home = within(nav).getByRole('link', { name: /Home/ });
    expect(within(home).getByText('7').className).toContain('badge');
  });

  it('keeps every menu link reachable by keyboard', () => {
    render(<Shell routes={routes} />);

    within(screen.getByRole('navigation', { name: 'Menu' }))
      .getAllByRole('link')
      .forEach((link) => expect(link.getAttribute('tabindex')).toBeNull());
  });

  it('folds the menu behind the menu button, which toggles it open', () => {
    render(<Shell routes={routes} />);

    const nav = screen.getByRole('navigation', { name: 'Menu' });
    const button = screen.getByRole('button', { name: 'Menu' });
    expect(button.getAttribute('aria-expanded')).toBe('false');
    expect(nav.className).not.toContain('open');
    fireEvent.click(button);
    expect(button.getAttribute('aria-expanded')).toBe('true');
    expect(nav.className).toContain('open');
  });
});

describe('Shell canvas', () => {
  it('shows step pills for the multi-step section, with the current one marked', () => {
    render(<Shell routes={routes} />);
    goTo('#/third');

    const steps = screen.getByRole('list', { name: 'Steps in this section' });
    expect(within(steps).getAllByRole('listitem')).toHaveLength(4);
    const current = within(steps).getByRole('link', { name: 'Third' });
    expect(current.getAttribute('aria-current')).toBe('step');
    expect(within(steps).getByRole('link', { name: 'Home' }).getAttribute('aria-current')).toBeNull();
  });

  it('shows the page heading in the current route and its one-line explanation', () => {
    render(<Shell routes={routes} />);
    goTo('#/lock');

    expect(screen.getByRole('heading', { level: 1, name: 'Lock and privacy' })).toBeTruthy();
    expect(screen.getByText('Set up and lock your books before you start.')).toBeTruthy();
  });

  it('shows the footer a route passes, and hides the network count it leaves out', () => {
    const withFooter: Route = { ...route('/first', 'First', 10, 'main'), footer: { networkCalls: 0 } };
    render(<Shell routes={[withFooter]} />);
    goTo('#/first');

    expect(screen.getByText('Stored: this PC, encrypted')).toBeTruthy();
    expect(screen.getByText('Network calls: 0')).toBeTruthy();
  });

  it('puts Back and Continue on the action bar for the flow steps', () => {
    render(<Shell routes={routes} />);
    goTo('#/third');

    expect(screen.getByRole('link', { name: /Back/ }).getAttribute('href')).toBe('#/first');
    expect(screen.getByRole('link', { name: /Continue/ }).getAttribute('href')).toBe('#/notes');
    expect(screen.getByText(/Esc back/)).toBeTruthy();
  });
});

describe('Shell status and first run', () => {
  it('shows the offline chip, and Books locked until a status read says unlocked', async () => {
    const first = render(<Shell routes={routes} />);
    const status = screen.getByRole('group', { name: 'Status' });
    expect(within(status).getByText('Offline · 0 network calls')).toBeTruthy();
    expect(within(status).getByText('Books locked')).toBeTruthy();
    first.unmount();

    resetVaultStatusForTests();
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => vaultResponse(true, true)));
    render(<Shell routes={routes} />);
    expect(await screen.findByText('Books unlocked')).toBeTruthy();
  });

  it('opens on the setup books screen until the books are set up', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => vaultResponse(false, false)));
    render(<Shell routes={routes} />);

    await waitFor(() => expect(window.location.hash).toBe('#/books'));
    act(() => {
      window.dispatchEvent(new HashChangeEvent('hashchange'));
    });
    expect(await screen.findByRole('heading', { name: 'Books screen' })).toBeTruthy();
  });

  it('opens on the flagged lock screen while the books exist but are locked, even with a later setup route', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => vaultResponse(true, false)));
    render(<Shell routes={routes} />);

    await waitFor(() => expect(window.location.hash).toBe('#/lock'));
    act(() => {
      window.dispatchEvent(new HashChangeEvent('hashchange'));
    });
    expect(await screen.findByRole('heading', { name: 'Lock and privacy screen' })).toBeTruthy();
  });

  it('lets the reader navigate once the books are unlocked', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => vaultResponse(true, true)));
    render(<Shell routes={routes} />);
    goTo('#/third');

    expect(await screen.findByText('Books unlocked')).toBeTruthy();
    expect(window.location.hash).toBe('#/third');
    expect(screen.getByRole('heading', { name: 'Third screen' })).toBeTruthy();
  });
});
