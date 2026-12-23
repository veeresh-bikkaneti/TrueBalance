import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ReportsScreen } from './ReportsScreen';

/**
 * BG-240: the Close the year tab rendered only the books' tax year, so locking a prior
 * year was impossible from the screen although POST /api/ledger/years/{year}/close
 * accepts any year. The tab now offers a year selector listing every year the periods
 * know about (plus the tax year), defaulting to the tax year, and the whole tab —
 * months, lock, unimported-papers leave-out tickboxes, reopen — follows the selected
 * year. These tests drive the screen with the real request bodies.
 */

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
});

interface Call {
  url: string;
  method: string;
  body: unknown;
}

function install(handler: (call: Call) => Response) {
  const calls: Call[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      const call: Call = {
        url: String(url),
        method: init?.method ?? 'GET',
        body: typeof init?.body === 'string' ? JSON.parse(init.body) : undefined,
      };
      calls.push(call);
      return handler(call);
    }),
  );
  return calls;
}

const settings = () => json({ kinds: [], current: { kind: 'sole-proprietor', taxYear: 2026 } });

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

/** One open month in 2025 and one in 2026, the shape /api/ledger/periods sends. */
const periods = () =>
  json([
    { id: 'p2025', name: 'January 2025', startDate: '2025-01-01', endDate: '2025-01-31', isLocked: false },
    { id: 'p2026', name: 'January 2026', startDate: '2026-01-01', endDate: '2026-01-31', isLocked: false },
  ]);

async function openCloseTab() {
  render(<ReportsScreen />);
  await screen.findByText('No rows in this range.');
  fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));
  await screen.findByRole('button', { name: /Lock calendar year/ });
}

describe('Close the year year selector (BG-240)', () => {
  it('lists every year the periods know about, defaulting to the tax year', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) return periods();
      if (call.url === '/api/papers') return json([]);
      return json({ error: 'nope' }, 400);
    });

    await openCloseTab();

    const picker = (await screen.findByRole('combobox', { name: 'Year' })) as HTMLSelectElement;
    expect([...picker.querySelectorAll('option')].map((option) => option.textContent)).toEqual(['2025', '2026']);
    expect(picker.value).toBe('2026');
    expect(screen.getByRole('button', { name: 'Lock calendar year 2026' })).toBeTruthy();
  });

  it('locks a prior year from the screen with the real request body', async () => {
    const calls = install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) return periods();
      if (call.url === '/api/papers') return json([]);
      if (call.url.includes('/close')) return json({ year: 2025, periodsLocked: 12, unpostedStagedRows: 0 });
      return json({ error: 'nope' }, 400);
    });

    await openCloseTab();

    fireEvent.change(screen.getByRole('combobox', { name: 'Year' }), { target: { value: '2025' } });
    const lock = await screen.findByRole('button', { name: 'Lock calendar year 2025' });
    fireEvent.click(lock);
    fireEvent.click(await screen.findByRole('button', { name: 'Confirm' }));

    await waitFor(() => {
      const close = calls.find((call) => call.url === '/api/ledger/years/2025/close');
      expect(close).toBeTruthy();
      expect(close?.method).toBe('POST');
      expect(close?.body).toEqual({ allowUnimportedPapers: false });
    });
    expect(await screen.findByText(/Locked 12 periods/)).toBeTruthy();
  });

  it('keeps the unimported-papers leave-out flow working for the selected prior year', async () => {
    let leftOut = false;
    const calls = install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) return periods();
      if (call.url === '/api/papers/p1/left-out') {
        const body = call.body as { leftOut?: boolean; reason?: string };
        leftOut = Boolean(body.leftOut && body.reason?.trim());
        return json({
          id: 'p1',
          leftOutOnPurpose: leftOut,
          leftOutReason: leftOut ? 'Not a business paper' : null,
          status: leftOut ? 'Left out' : 'Needs you',
        });
      }
      if (call.url === '/api/papers') {
        return json([
          {
            id: 'p1',
            fileName: 'half-added.csv',
            status: leftOut ? 'Left out' : 'Needs you',
            ready: 'done',
            leftOutOnPurpose: leftOut,
            leftOutReason: leftOut ? 'Not a business paper' : null,
          },
        ]);
      }
      if (call.url.includes('/close')) return json({ year: 2025, periodsLocked: 12, unpostedStagedRows: 2 });
      return json({ error: 'nope' }, 400);
    });

    await openCloseTab();

    fireEvent.change(screen.getByRole('combobox', { name: 'Year' }), { target: { value: '2025' } });

    // The leave-out list still gates the lock, now for the selected year.
    expect(await screen.findByText(/Unimported papers in your inbox \(1\)/)).toBeTruthy();
    const lock = screen.getByRole('button', { name: 'Lock calendar year 2025' }) as HTMLButtonElement;
    expect(lock.disabled).toBe(true);
    fireEvent.change(screen.getByRole('textbox', { name: 'Reason for leaving out half-added.csv' }), {
      target: { value: 'Not a business paper' },
    });
    fireEvent.click(screen.getByRole('checkbox'));
    await waitFor(() => {
      expect((screen.getByRole('button', { name: 'Lock calendar year 2025' }) as HTMLButtonElement).disabled).toBe(false);
    });

    fireEvent.click(screen.getByRole('button', { name: 'Lock calendar year 2025' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Confirm' }));

    await waitFor(() => {
      const close = calls.find((call) => call.url === '/api/ledger/years/2025/close');
      // The paper is left out on the server, so the close no longer needs the override.
      expect(close?.body).toEqual({ allowUnimportedPapers: false });
    });
  });
});
