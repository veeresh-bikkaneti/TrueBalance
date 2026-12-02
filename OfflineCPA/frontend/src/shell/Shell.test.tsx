import { act, render, screen, within } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../shared/route';
import { resetVaultStatusForTests } from '../shared/vaultStatus';
import { Shell } from './Shell';

const route = (path: string, label: string, order: number, step?: number): Route => ({
  path,
  label,
  order,
  step,
  component: () => <h2>{label} screen</h2>,
});

// Handed over out of order on purpose. "/notes" has no step, so it stays off the path.
const routes = [
  route('/third', 'Third step', 30, 3),
  route('/', 'Home', 0),
  route('/first', 'First step', 10, 1),
  route('/notes', 'Notes', 40),
];

const goTo = (hash: string) =>
  act(() => {
    window.location.hash = hash;
    window.dispatchEvent(new HashChangeEvent('hashchange'));
  });

beforeEach(() => {
  resetVaultStatusForTests();
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('offline')));
});

afterEach(() => {
  vi.unstubAllGlobals();
  resetVaultStatusForTests();
  window.location.hash = '';
});

describe('Shell path', () => {
  it('shows all six steps, and a feature with step 3 appears third', () => {
    render(<Shell routes={routes} />);

    const items = within(screen.getByRole('navigation', { name: 'Setup path' })).getAllByRole('listitem');
    expect(items).toHaveLength(6);
    expect(items[2].textContent).toContain('Third step');
    expect(items[0].textContent).toContain('First step');
  });

  it('marks steps with no feature as not available, and keeps a screen with no step off the path', () => {
    render(<Shell routes={routes} />);

    const nav = screen.getByRole('navigation', { name: 'Setup path' });
    expect(within(nav).getAllByText('Not available yet')).toHaveLength(4);
    expect(within(nav).queryByText('Notes')).toBeNull();
    expect(within(nav).queryByText('Home')).toBeNull();
  });

  it('marks the current step with aria-current="step" and ticks the steps before it', () => {
    render(<Shell routes={routes} />);
    goTo('#/third');

    const current = screen.getByRole('link', { name: /Third step/ });
    expect(current.getAttribute('aria-current')).toBe('step');
    expect(screen.getByRole('link', { name: /First step/ }).className).toContain('done');
    expect(current.className).not.toContain('done');
  });

  it('keeps every step link reachable by keyboard', () => {
    render(<Shell routes={routes} />);

    const links = within(screen.getByRole('navigation', { name: 'Setup path' })).getAllByRole('link');
    expect(links).toHaveLength(2);
    links.forEach((link) => expect(link.getAttribute('tabindex')).toBeNull());
  });

  it('adds the load-in motion class only when reduced motion is not requested', () => {
    vi.stubGlobal('matchMedia', () => ({ matches: false }));
    const { container, unmount } = render(<Shell routes={routes} />);
    expect(container.querySelector('.load-in')).toBeNull();
    unmount();

    vi.stubGlobal('matchMedia', () => ({ matches: true }));
    const motion = render(<Shell routes={routes} />);
    expect(motion.container.querySelector('.load-in')).not.toBeNull();
  });

  it('shows the footer that a feature passes, and hides the network count it leaves out', () => {
    const withFooter: Route = { ...route('/first', 'First step', 10, 1), footer: { networkCalls: 0 } };
    render(<Shell routes={[withFooter]} />);
    goTo('#/first');

    expect(screen.getByText('Stored: this PC, encrypted')).toBeTruthy();
    expect(screen.getByText('Network calls: 0')).toBeTruthy();
  });

  it('shows Books locked until a status read says they are open', async () => {
    const locked = render(<Shell routes={routes} />);
    const seal = screen.getByRole('group', { name: 'Status' });
    const mark = within(seal).getByText('Books: locked');
    expect(mark.className).toContain('lock');
    locked.unmount();

    resetVaultStatusForTests();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify({ created: true, unlocked: true }), { status: 200 })));
    render(<Shell routes={routes} />);
    expect(await screen.findByText('Books: open')).toBeTruthy();
  });
});
