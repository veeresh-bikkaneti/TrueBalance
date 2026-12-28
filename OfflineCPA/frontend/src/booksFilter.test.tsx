import { render, screen, waitFor } from '@testing-library/react';
import { afterEach, expect, it, vi } from 'vitest';

import { route as vendorsRoute } from './features/vendors/route';
import type { Route } from './shared/route';
import { Shell } from './shell/Shell';

afterEach(() => {
  vi.unstubAllGlobals();
});

const home: Route = { path: '/', label: 'Home', order: 0, section: 'main', icon: () => null, component: () => <p>home</p> };

it.each([['household', false], ['s-corporation', true]] as const)('lists the 1099 vendors page in %s books: %s', async (kind, listed) => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) =>
    new Response(JSON.stringify(url === '/api/books/settings' ? { kinds: [], current: { kind, taxYear: 2026 } } : { error: 'nope' }), {
      status: url === '/api/books/settings' ? 200 : 400,
      headers: { 'Content-Type': 'application/json' },
    })));
  render(<Shell routes={[home, vendorsRoute]} />);
  await waitFor(() => expect(screen.getByText('2026', { exact: false })).toBeTruthy());
  expect(screen.queryByText('1099 vendors') !== null).toBe(listed);
});
