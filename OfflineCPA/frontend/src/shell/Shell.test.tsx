import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import type { Route } from '../shared/route';

import { refreshVaultStatus, resetVaultStatusForTests } from '../shared/vaultStatus';

import { Shell } from './Shell';

import { StepEyebrow } from '../shared/StepEyebrow';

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
  wizard: true,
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

// A screen with a form field, so the Escape key can be pressed while typing.
const fieldRoutes: Route[] = [
  route('/first', 'First', 10, 'main'),
  {
    ...route('/third', 'Third', 30, 'main'),
    component: () => (
      <div>
        <h2>Third screen</h2>
        <label>
          Note
          <input aria-label="Note" />
        </label>
      </div>
    ),
  },
];

// Two screens that take their step number from the route list the shell hands them.
const stepRoutes: Route[] = [
  {
    path: '/one',
    label: 'One',
    order: 10,
    section: 'main',
    wizard: true,
    icon: () => null,
    component: ({ routes: given }) => <StepEyebrow routes={given} path="/one" />,
  },
  {
    path: '/two',
    label: 'Two',
    order: 20,
    section: 'main',
    wizard: true,
    icon: () => null,
    component: ({ routes: given }) => <StepEyebrow routes={given} path="/two" />,
  },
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

  it('closes the open menu with its own Close button, since the menu covers the Menu button', () => {
    render(<Shell routes={routes} />);
    const toggle = screen.getByRole('button', { name: 'Menu' });
    fireEvent.click(toggle);
    expect(toggle.getAttribute('aria-expanded')).toBe('true');

    fireEvent.click(within(screen.getByRole('navigation', { name: 'Menu' })).getByRole('button', { name: 'Close' }));

    expect(toggle.getAttribute('aria-expanded')).toBe('false');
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

  it('numbers only the wizard screens, so a menu screen is not a step of one (BG-130)', () => {
    const mixed: Route[] = [
      route('/first', 'First', 10, 'main'),
      route('/second', 'Second', 20, 'main', undefined, { wizard: false }),
      {
        ...route('/third', 'Third', 30, 'main'),
        component: ({ routes: given }) => <StepEyebrow routes={given} path="/third" />,
      },
    ];
    render(<Shell routes={mixed} />);
    goTo('#/second');

    expect(screen.queryByRole('list', { name: 'Steps in this section' })).toBeNull();
    expect(screen.queryByRole('button', { name: /Continue/ })).toBeNull();

    goTo('#/third');
    const steps = screen.getByRole('list', { name: 'Steps in this section' });
    expect(within(steps).getAllByRole('listitem')).toHaveLength(2);
    expect(screen.getByText('Step 2 of 2').textContent).toBe('Step 2 of 2');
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
    // BG-210: Continue is a real button, so keyboard and role-based navigation reach the next step.
    const cont = screen.getByRole('button', { name: /Continue/ });
    expect(screen.queryByRole('link', { name: /Continue/ })).toBeNull();
    fireEvent.click(cont);
    expect(window.location.hash).toBe('#/notes');
    expect(screen.getByText(/Esc back/)).toBeTruthy();
  });
});

describe('Shell status and first run', () => {
  it('shows the offline chip, and Books locked until a status read says unlocked', async () => {
    const first = render(<Shell routes={routes} />);
    const status = screen.getByRole('group', { name: 'Status' });
    expect(within(status).getByText('Offline · books stay on this PC')).toBeTruthy();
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

  it('keeps the lock screen reachable before the books are set up, so setup can finish', async () => {
    // Setup is one path: pick the books, then set the passphrase. While the vault does not
    // exist yet the guard must let the person stand on the lock screen, or the passphrase
    // step can never be reached and setup can never finish.
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => vaultResponse(false, false)));
    render(<Shell routes={routes} />);

    await waitFor(() => expect(window.location.hash).toBe('#/books'));
    goTo('#/lock');

    expect(await screen.findByRole('heading', { name: 'Lock and privacy screen' })).toBeTruthy();
    expect(window.location.hash).toBe('#/lock');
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

  it('keeps a half-typed form when Escape is pressed inside the field', () => {
    render(<Shell routes={fieldRoutes} />);
    goTo('#/third');

    const field = screen.getByLabelText('Note') as HTMLInputElement;
    fireEvent.change(field, { target: { value: 'half typed' } });
    fireEvent.keyDown(field, { key: 'Escape' });

    // Escape inside a field never leaves the screen, so nothing typed is lost.
    expect(window.location.hash).toBe('#/third');
    expect((screen.getByLabelText('Note') as HTMLInputElement).value).toBe('half typed');
  });

  it('still goes back a screen on Escape when no field is focused', () => {
    render(<Shell routes={routes} />);
    goTo('#/third');

    fireEvent.keyDown(document.body, { key: 'Escape' });

    expect(window.location.hash).toBe('#/first');
  });

  it('numbers a step screen from the same list the step pills count', () => {
    render(<Shell routes={stepRoutes} />);
    goTo('#/two');

    const steps = screen.getByRole('list', { name: 'Steps in this section' });
    const pills = within(steps).getAllByRole('listitem');
    const currentIndex = pills.findIndex((pill) => pill.querySelector('[aria-current="step"]') !== null);

    // The number on screen and the pill count come from one list, so they always agree.
    expect(currentIndex).toBe(1);
    expect(screen.getByText(/^Step \d+ of \d+$/).textContent).toBe(`Step ${currentIndex + 1} of ${pills.length}`);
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

describe('BG-227 a hash query string still routes to its screen', () => {
  it('renders the screen for #/third?fix=abc instead of NotFound', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => vaultResponse(true, true)));
    render(<Shell routes={routes} />);
    goTo('#/third?fix=abc-123');

    expect(await screen.findByText('Books unlocked')).toBeTruthy();
    expect(screen.getByRole('heading', { name: 'Third screen' })).toBeTruthy();
    expect(screen.queryByText(/page not found/i)).toBeNull();
  });

  it('renders the screen for #/notes?fix=abc&other=1 with multiple query params', async () => {
    vi.stubGlobal('fetch', vi.fn().mockImplementation(async () => vaultResponse(true, true)));
    render(<Shell routes={routes} />);
    goTo('#/notes?fix=abc&other=1');

    expect(await screen.findByText('Books unlocked')).toBeTruthy();
    expect(screen.getByRole('heading', { name: 'Notes screen' })).toBeTruthy();
  });
});

describe('BG-222 the business name in the window title', () => {
  const settingsResponse = (businessName: string) =>
    new Response(
      JSON.stringify({
        kinds: [{ kind: 'sole-proprietor', label: 'Sole proprietor', description: '', taxYears: [2026] }],
        current: {
          kind: 'sole-proprietor',
          chartName: 'Sole proprietor',
          accountCount: 30,
          taxYear: 2026,
          taxFormMap: null,
          accountingBasis: 'cash',
          businessName,
        },
      }),
      { status: 200 },
    );

  const byUrl = (handlers: Record<string, () => Response>) =>
    vi.fn().mockImplementation(async (url: string) => {
      for (const [fragment, respond] of Object.entries(handlers)) {
        if (url.includes(fragment)) return respond();
      }
      return vaultResponse(true, true);
    });

  it('reads TrueBalance - <business name> once books are open, and the app bar shows the name', async () => {
    vi.stubGlobal(
      'fetch',
      byUrl({
        'vault/status': () => vaultResponse(true, true),
        'books/settings': () => settingsResponse('Example Studio'),
      }),
    );
    render(<Shell routes={routes} />);

    expect(await screen.findByText('Books unlocked')).toBeTruthy();
    await waitFor(() => expect(document.title).toBe('TrueBalance - Example Studio'));
    expect(screen.getByText('Example Studio · 2026')).toBeTruthy();
  });

  it('keeps the window TrueBalance alone before the books exist', async () => {
    vi.stubGlobal(
      'fetch',
      byUrl({
        'vault/status': () => vaultResponse(false, false),
        'books/settings': () =>
          new Response(
            JSON.stringify({
              kinds: [{ kind: 'sole-proprietor', label: 'Sole proprietor', description: '', taxYears: [2026] }],
              current: null,
            }),
            { status: 200 },
          ),
      }),
    );
    render(<Shell routes={routes} />);

    await waitFor(() => expect(document.title).toBe('TrueBalance'));
    expect(screen.queryByText(/· 20\d\d/)).toBeNull();
  });

  it('says locked after a restore but leaves the receipt up until the person moves on', async () => {
    let unlocked = true;
    vi.stubGlobal('fetch', vi.fn(async (url: string) => new Response(
      JSON.stringify(String(url).endsWith('/vault/status') ? { created: true, unlocked, rollbackIncomplete: false } : { kinds: [], current: null }),
      { status: 200 },
    )));
    window.location.hash = '#/settings';
    render(<Shell routes={[
      route('#/home', 'Home', 1, 'main'),
      route('#/books', 'Books', 2, 'setup'),
      route('#/lock', 'Lock', 3, 'setup', undefined, { lockScreen: true }),
      route('#/settings', 'Settings', 4, 'setup'),
    ]} />);
    await screen.findByText('Books unlocked');

    unlocked = false;
    await act(() => refreshVaultStatus({ keepScreen: true }));
    expect(screen.getByText('Books locked')).toBeTruthy();
    expect(window.location.hash).toBe('#/settings');

    await act(() => refreshVaultStatus());
    await waitFor(() => expect(window.location.hash).toBe('#/lock'));
  });
});
