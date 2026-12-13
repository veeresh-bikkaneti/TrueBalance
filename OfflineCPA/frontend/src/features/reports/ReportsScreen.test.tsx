import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ReportsScreen } from './ReportsScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
});

interface Call {
  url: string;
  method: string;
}

function install(handler: (call: Call) => Response) {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      const call = { url, method: init?.method ?? 'GET' };
      return handler(call);
    }),
  );
}

const settings = () => json({ kinds: [], current: { kind: 'household', taxYear: 2026 } });

const emptyReport = () => json({
  report: {
    name: 'profit-and-loss',
    title: 'Profit and loss',
    periodLabel: 'Tax year 2026 (recordkeeping support only; not tax or legal advice)',
    columns: ['Name', 'Amount'],
    rows: [],
  },
  warnings: [],
});

describe('ReportsScreen', () => {
  it('shows an empty report', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);

    expect(await screen.findByText('No rows in this range.')).toBeTruthy();
    expect(screen.queryByText('Pretend Bakery')).toBeNull();
  });

  it('shows a report error', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) {
        return json({ error: 'The report could not be built. Nothing was saved. Try again.' }, 500);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);

    expect(await screen.findByRole('alert')).toHaveProperty(
      'textContent',
      'The report could not be built. Nothing was saved. Try again.',
    );
  });

  it('names the open period on the lock button', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) {
        return json([{
          id: 'p1',
          name: 'March 2027',
          startDate: '2027-03-01',
          endDate: '2027-03-31',
          isLocked: false,
        }]);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    expect(await screen.findByRole('button', { name: 'Lock March 2027' })).toBeTruthy();
    const reopen = screen.getByRole('button', { name: 'Reopen' }) as HTMLButtonElement;
    expect(reopen.disabled).toBe(true);
    fireEvent.change(screen.getByPlaceholderText('UNLOCK March 2027'), { target: { value: 'UNLOCK March 2027' } });
    expect(reopen.disabled).toBe(false);
  });

  it('shows the year on an audit date outside the tax year and keeps masked details', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/audit')) {
        return json([
          { occurredAtUtc: '2025-12-31T15:00:00Z', action: 'Posted', details: 'payee hidden' },
          { occurredAtUtc: '2026-01-03T15:00:00Z', action: 'Posted', details: 'owner' },
        ]);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Audit log' }));

    expect(await screen.findByText('Dec 31, 2025')).toBeTruthy();
    expect(screen.getByText('Jan 3')).toBeTruthy();
    expect(screen.getByText('payee hidden')).toBeTruthy();
    expect(screen.queryByText('2025-12-31T15:00:00Z')).toBeNull();
  });
});
