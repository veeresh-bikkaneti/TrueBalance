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

  it('locks the displayed year and reopens only a locked period inside it', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) {
        return json([
          { id: 'p2025', name: 'December 2025', startDate: '2025-12-01', endDate: '2025-12-31', isLocked: true },
          { id: 'p1', name: 'January 2026', startDate: '2026-01-01', endDate: '2026-01-31', isLocked: true },
          { id: 'p2', name: 'February 2026', startDate: '2026-02-01', endDate: '2026-02-28', isLocked: false },
        ]);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    expect(await screen.findByRole('button', { name: 'Lock calendar year 2026' })).toBeTruthy();
    expect(screen.getByRole('heading', { name: 'Reopen January 2026' })).toBeTruthy();
    const reopen = screen.getByRole('button', { name: 'Reopen' }) as HTMLButtonElement;
    expect(reopen.disabled).toBe(true);
    fireEvent.change(screen.getByPlaceholderText('UNLOCK January 2026'), { target: { value: 'UNLOCK January 2026' } });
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

  it('builds the CPA packet with feedback and names the saved file (BG-139)', async () => {
    Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:fake'), revokeObjectURL: vi.fn() });
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/exports/cpa-packet')) {
        return new Response(new Blob(['zip']), { status: 200, headers: { 'Content-Type': 'application/zip' } });
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    const button = await screen.findByRole('button', { name: 'Build CPA packet' });
    fireEvent.click(button);

    // Afterwards the screen names the file and the button is back.
    const status = await screen.findByRole('status');
    expect(status.textContent).toContain('TrueBalance_CPA_Packet_2026.zip saved');
    expect(await screen.findByRole('button', { name: 'Build CPA packet' })).toBeTruthy();
  });

  it('shows the packet error when the export fails (BG-139)', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/exports/cpa-packet')) {
        return json({ error: 'The packet could not be built. Nothing was saved.' }, 500);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Build CPA packet' }));

    expect((await screen.findByRole('alert')).textContent).toContain('The packet could not be built');
    expect(screen.queryByRole('status')).toBeNull();
  });
});
