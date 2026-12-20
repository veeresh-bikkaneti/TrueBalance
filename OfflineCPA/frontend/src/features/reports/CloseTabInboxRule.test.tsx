import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ReportsScreen } from './ReportsScreen';

/**
 * BG-173 + BG-179 (decision 8): Close the year reads the same one inbox rule as
 * Home and the inbox chips — shared/inboxRule, mirroring the backend
 * InboxRule.IsUnimported (ready stage done AND status Ready means imported).
 */

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
});

function install(handler: (url: string) => Response) {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => handler(String(url))));
}

const settings = () => json({ kinds: [], current: { kind: 'household', taxYear: 2026 } });

const emptyReport = () =>
  json({
    report: {
      name: 'profit-and-loss',
      title: 'Profit and loss',
      periodLabel: 'Tax year 2026',
      columns: ['Name', 'Amount'],
      rows: [],
    },
    warnings: [],
  });

describe('Close the year inbox rule (BG-173/BG-179)', () => {
  it('counts a paper whose ready stage is done but whose status is not Ready as unimported', async () => {
    install((url) => {
      if (url.includes('/api/books/settings')) return settings();
      if (url.includes('format=json')) return emptyReport();
      if (url.includes('/api/ledger/periods')) return json([]);
      if (url === '/api/papers') {
        return json([
          // Ready stage done, but the status never reached Ready: the backend rule
          // (ReadyStage != Done || Status != "Ready") still calls this unimported.
          { id: 'p1', fileName: 'half-added.csv', status: 'Needs you', ready: 'done' },
          { id: 'p2', fileName: 'added.csv', status: 'Ready', ready: 'done' },
        ]);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    // Only the half-added paper is named; the imported one is not.
    expect(await screen.findByText(/Unimported papers in your inbox \(1\)/)).toBeTruthy();
    expect(screen.getByText('half-added.csv')).toBeTruthy();
    expect(screen.queryByText('added.csv')).toBeNull();

    // Lock stays off until the one unimported paper is confirmed left out.
    const lock = screen.getByRole('button', { name: 'Lock calendar year 2026' }) as HTMLButtonElement;
    expect(lock.disabled).toBe(true);
    fireEvent.click(screen.getByRole('checkbox'));
    expect((screen.getByRole('button', { name: 'Lock calendar year 2026' }) as HTMLButtonElement).disabled).toBe(false);
  });

  it('offers no leave-out list when every paper is imported per the one rule', async () => {
    install((url) => {
      if (url.includes('/api/books/settings')) return settings();
      if (url.includes('format=json')) return emptyReport();
      if (url.includes('/api/ledger/periods')) return json([]);
      if (url === '/api/papers') return json([{ id: 'p2', fileName: 'added.csv', status: 'Ready', ready: 'done' }]);
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    expect(await screen.findByRole('button', { name: 'Lock calendar year 2026' })).toBeTruthy();
    expect(screen.queryByText(/Unimported papers in your inbox/)).toBeNull();
    expect((screen.getByRole('button', { name: 'Lock calendar year 2026' }) as HTMLButtonElement).disabled).toBe(false);
  });
});
