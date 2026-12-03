import { render, screen, within } from '@testing-library/react';

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { resetVaultStatusForTests } from './shared/vaultStatus';

import App from './App';

beforeEach(() => {
  resetVaultStatusForTests();
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('offline')));
});

afterEach(() => {
  vi.unstubAllGlobals();
  resetVaultStatusForTests();
});

describe('App', () => {
  it('shows Home at #/ with the app mark and the left menu', () => {
    window.location.hash = '#/';
    render(<App />);

    expect(screen.getAllByText('TrueBalance').length).toBeGreaterThan(0);
    const nav = screen.getByRole('navigation', { name: 'Menu' });
    expect(within(nav).getByRole('link', { name: /Home/ })).toBeTruthy();
    expect(within(nav).getByText('Setup')).toBeTruthy();
    expect(screen.getByText(/Your screens/)).toBeTruthy();
  });

  it('shows the not-found page at #/nowhere', () => {
    window.location.hash = '#/nowhere';
    render(<App />);

    expect(screen.getByRole('heading', { name: 'Page not found' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Go to Home' }).getAttribute('href')).toBe('#/');
  });
});
