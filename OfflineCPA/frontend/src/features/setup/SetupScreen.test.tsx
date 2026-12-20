import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { Route } from '../../shared/route';
import { SetupScreen, type BookSettings } from './SetupScreen';

// The shell hands every screen the sorted route list, so this stands in for the real one.
const routes: Route[] = [
  { path: '/setup', label: 'Books', order: 100, section: 'setup', icon: () => null, component: () => null },
  { path: '/vault', label: 'Lock them', order: 200, section: 'setup', icon: () => null, component: () => null },
];

const kinds = [
  { kind: 'household', label: 'Household', description: 'Budget and spending. No tax-form map.', taxYears: [] },
  { kind: 'sole-proprietor', label: 'Sole proprietor or single-member LLC', description: 'Maps to Schedule C.', taxYears: [2025, 2026] },
];

const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200 });

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('SetupScreen', () => {
  // BG-164: on a fresh launch the first settings read can fail while the books are
  // still opening; the screen retries once and only then shows an error.
  it('loads step 1 without an error when the first fresh-launch read fails and the retry answers', async () => {
    let reads = 0;
    const fetchMock = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async () => {
      reads += 1;
      if (reads === 1) return new Response(JSON.stringify({ error: 'Request failed (500)' }), { status: 500 });
      return json({ kinds, current: null } satisfies BookSettings);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SetupScreen routes={routes} />);

    expect(await screen.findByRole('heading', { name: 'Who are these books for?' })).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(reads).toBe(2);
  });

  it('offers Try again when the settings read keeps failing, and recovers on the next attempt', async () => {
    let reads = 0;
    const fetchMock = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async () => {
      reads += 1;
      if (reads <= 2) return new Response(JSON.stringify({ error: 'Request failed (500)' }), { status: 500 });
      return json({ kinds, current: null } satisfies BookSettings);
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SetupScreen routes={routes} />);

    expect(await screen.findByRole('alert')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('heading', { name: 'Who are these books for?' })).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('lists the kinds and the tax years before any books exist', async () => {
    const fetchMock = vi.fn().mockResolvedValue(json({ kinds, current: null } satisfies BookSettings));
    vi.stubGlobal('fetch', fetchMock);

    render(<SetupScreen routes={routes} />);

    expect(await screen.findByRole('heading', { name: 'Who are these books for?' })).toBeTruthy();
    expect(screen.getByLabelText(/Sole proprietor or single-member LLC/)).toBeTruthy();
    // Household has no tax map, so the year appears only once a kind with maps is picked.
    expect(screen.queryByLabelText('Tax year')).toBeNull();
    fireEvent.click(screen.getByLabelText(/Sole proprietor or single-member LLC/));
    expect(screen.getByLabelText('Tax year')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Set up books' })).toBeTruthy();
    expect(fetchMock.mock.calls[0][0]).toBe('/api/books/settings');
  });

  it('shows the saved settings read-only once they exist, with no form', async () => {
    const current = { kind: 'sole-proprietor', chartName: 'Sole proprietor', accountCount: 42, taxYear: 2026, taxFormMap: 'Schedule C' };
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(json({ kinds, current })));

    render(<SetupScreen routes={routes} />);

    expect(await screen.findByRole('heading', { name: 'Your books are set up' })).toBeTruthy();
    expect(screen.getByText('Sole proprietor, 42 accounts')).toBeTruthy();
    expect(screen.getByText('Schedule C')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Set up books' })).toBeNull();
    await waitFor(() => expect(screen.queryByLabelText('Tax year')).toBeNull());
  });

  it('sends the chosen tax year with the set-up request', async () => {
    const posted: unknown[] = [];
    const fetchMock = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async (url, init) => {
      if (init?.method === 'POST' && url === '/api/books/setup') {
        posted.push(JSON.parse(String(init.body)));
        return json({ kind: 'sole-proprietor', accountsAdded: 3 });
      }
      return json({ kinds, current: null });
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SetupScreen routes={routes} />);
    fireEvent.click(await screen.findByLabelText(/Sole proprietor or single-member LLC/));
    fireEvent.change(screen.getByLabelText('Tax year'), { target: { value: '2025' } });
    fireEvent.click(screen.getByRole('button', { name: 'Set up books' }));

    await waitFor(() =>
      expect(posted).toEqual([{ kind: 'sole-proprietor', taxYear: 2025, businessName: '' }]),
    );
  });

  it('sends the business name typed at setup, trimmed, and reads it back on the summary', async () => {
    const posted: unknown[] = [];
    const fetchMock = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(async (url, init) => {
      if (init?.method === 'POST' && url === '/api/books/setup') {
        posted.push(JSON.parse(String(init.body)));
        return json({ kind: 'sole-proprietor', accountsAdded: 3 });
      }
      if (url === '/api/books/settings' && posted.length > 0) {
        return json({
          kinds,
          current: {
            kind: 'sole-proprietor',
            chartName: 'Sole proprietor chart',
            accountCount: 3,
            taxYear: 2026,
            taxFormMap: 'Schedule C',
            businessName: 'Example Studio',
          },
        });
      }
      return json({ kinds, current: null });
    });
    vi.stubGlobal('fetch', fetchMock);

    render(<SetupScreen routes={routes} />);
    fireEvent.click(await screen.findByLabelText(/Sole proprietor or single-member LLC/));
    fireEvent.change(screen.getByLabelText('Business name'), { target: { value: '  Example Studio  ' } });
    fireEvent.click(screen.getByRole('button', { name: 'Set up books' }));

    await waitFor(() =>
      expect(posted).toEqual([
        { kind: 'sole-proprietor', taxYear: 2026, businessName: 'Example Studio' },
      ]),
    );
    expect(await screen.findByText('Example Studio')).toBeTruthy();
  });
});
