import { fireEvent, render, screen, waitFor } from '@testing-library/react';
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
  body: unknown;
}

function install(handler: (call: Call) => Response) {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      const call: Call = {
        url: String(url),
        method: init?.method ?? 'GET',
        body: typeof init?.body === 'string' ? JSON.parse(init.body) : undefined,
      };
      return handler(call);
    }),
  );
}

const settings = () => json({ kinds: [], current: { kind: 'household', taxYear: 2026 } });

/** Watches URL.createObjectURL so a test can assert the blob path is never used (BG-149). */
function watchObjectURL() {
  const createObjectURL = vi.fn(() => 'blob:fake');
  Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() });
  return createObjectURL;
}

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
    // December 2025 is locked but outside the displayed year, so only January 2026 is offered.
    const picker = (await screen.findByRole('combobox', { name: 'Period to reopen' })) as HTMLSelectElement;
    expect([...picker.querySelectorAll('option')].map((option) => option.textContent)).toEqual(['January 2026']);
    const reopen = screen.getByRole('button', { name: 'Reopen' }) as HTMLButtonElement;
    expect(reopen.disabled).toBe(true);
    fireEvent.change(screen.getByPlaceholderText('UNLOCK January 2026'), { target: { value: 'UNLOCK January 2026' } });
    expect(reopen.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText('Why reopen this period?'), { target: { value: 'Late bill' } });
    expect(reopen.disabled).toBe(false);
  });

  it('refuses a reopen phrase that only contains the expected words (BG-144)', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) {
        return json([
          { id: 'p1', name: 'January 2026', startDate: '2026-01-01', endDate: '2026-01-31', isLocked: true },
        ]);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    const reopen = (await screen.findByRole('button', { name: 'Reopen' })) as HTMLButtonElement;
    const input = await screen.findByPlaceholderText('UNLOCK January 2026');
    fireEvent.change(input, { target: { value: 'XUNLOCK January 2026Y' } });
    expect(reopen.disabled).toBe(true);
    fireEvent.change(input, { target: { value: 'UNLOCK January 2026' } });
    fireEvent.change(screen.getByLabelText('Why reopen this period?'), { target: { value: 'Late bill' } });
    expect(reopen.disabled).toBe(false);
  });

  it('lets the owner pick any locked period of the year, not only the latest (BG-144)', async () => {
    const calls: Call[] = [];
    install((call) => {
      calls.push(call);
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) {
        return json([
          { id: 'p2025', name: 'December 2025', startDate: '2025-12-01', endDate: '2025-12-31', isLocked: true },
          { id: 'p1', name: 'January 2026', startDate: '2026-01-01', endDate: '2026-01-31', isLocked: true },
          { id: 'p2', name: 'February 2026', startDate: '2026-02-01', endDate: '2026-02-28', isLocked: false },
          { id: 'p3', name: 'March 2026', startDate: '2026-03-01', endDate: '2026-03-31', isLocked: true },
        ]);
      }
      if (call.url.includes('/reopen')) return json({});
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    // Only the locked periods inside the displayed year are offered, December 2025 is not.
    const picker = (await screen.findByRole('combobox', { name: 'Period to reopen' })) as HTMLSelectElement;
    expect([...picker.querySelectorAll('option')].map((option) => option.textContent)).toEqual([
      'January 2026',
      'March 2026',
    ]);

    // The earlier month can be picked, not just the latest one.
    fireEvent.change(picker, { target: { value: 'p1' } });
    fireEvent.change(screen.getByPlaceholderText('UNLOCK January 2026'), { target: { value: 'UNLOCK January 2026' } });
    fireEvent.change(screen.getByLabelText('Why reopen this period?'), { target: { value: 'Late bill' } });
    const reopen = screen.getByRole('button', { name: 'Reopen' }) as HTMLButtonElement;
    expect(reopen.disabled).toBe(false);
    fireEvent.click(reopen);

    await waitFor(() =>
      expect(calls.some((call) => call.url.includes('/api/ledger/periods/p1/reopen') && call.method === 'POST')).toBe(true),
    );
    expect(await screen.findByText(/January 2026 is open again/)).toBeTruthy();
  });

  it('asks for confirmation before locking the year, and only Confirm calls the API (BG-144)', async () => {
    const calls: Call[] = [];
    install((call) => {
      calls.push(call);
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) return json([]);
      if (call.url.includes('/api/reconcile/unreconciled?through=2026-12-31')) {
        return json([{ code: '1000', name: 'Operating Checking' }]);
      }
      if (call.url.includes('/api/ledger/years/2026/close')) {
        return json({ year: 2026, periodsLocked: 12, unpostedStagedRows: 0 });
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    fireEvent.click(await screen.findByRole('button', { name: 'Lock calendar year 2026' }));

    // The click alone calls nothing: the panel names the year and the consequence.
    expect(calls.some((call) => call.url.includes('/close'))).toBe(false);
    expect(await screen.findByText(/This locks all 12 months of 2026/)).toBeTruthy();
    expect(screen.getByText(/Locked months refuse new posts/)).toBeTruthy();
    expect(await screen.findByText(/Not reconciled through the end of 2026: 1000 Operating Checking\./)).toBeTruthy();
    expect((screen.getByRole('button', { name: 'Confirm' }) as HTMLButtonElement).disabled).toBe(false);

    // Cancel backs out and still calls nothing.
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(calls.some((call) => call.url.includes('/close'))).toBe(false);
    expect(screen.queryByText(/This locks all 12 months/)).toBeNull();

    // Only Confirm posts the close.
    fireEvent.click(screen.getByRole('button', { name: 'Lock calendar year 2026' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Confirm' }));
    await waitFor(() =>
      expect(
        calls.some((call) => call.url.includes('/api/ledger/years/2026/close') && call.method === 'POST'),
      ).toBe(true),
    );
    expect(await screen.findByText(/Locked 12 periods/)).toBeTruthy();
  });

  it('reopens the whole year with one typed phrase and shows the reopened count (BG-144)', async () => {
    const calls: Call[] = [];
    install((call) => {
      calls.push(call);
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) {
        return json([
          { id: 'p1', name: 'January 2026', startDate: '2026-01-01', endDate: '2026-01-31', isLocked: true },
          { id: 'p3', name: 'March 2026', startDate: '2026-03-01', endDate: '2026-03-31', isLocked: true },
        ]);
      }
      if (call.url.includes('/api/ledger/years/2026/reopen')) return json({ reopened: 2 });
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    const button = (await screen.findByRole('button', { name: 'Reopen the whole year' })) as HTMLButtonElement;
    expect(button.disabled).toBe(true);

    // A substring is not the phrase.
    const input = await screen.findByPlaceholderText('UNLOCK 2026');
    fireEvent.change(input, { target: { value: 'XUNLOCK 2026' } });
    expect(button.disabled).toBe(true);

    fireEvent.change(input, { target: { value: 'UNLOCK 2026' } });
    expect(button.disabled).toBe(true);
    fireEvent.change(screen.getByLabelText('Why reopen the year?'), { target: { value: ' CPA adjustment ' } });
    expect(button.disabled).toBe(false);
    fireEvent.click(button);

    await waitFor(() => {
      const call = calls.find((entry) => entry.url.includes('/api/ledger/years/2026/reopen'));
      expect(call?.method).toBe('POST');
      expect(call?.body).toEqual({ phrase: 'UNLOCK 2026', reason: 'CPA adjustment' });
    });
    expect(await screen.findByText(/Reopened 2 periods/)).toBeTruthy();
  });

  it('opens the reopen picker on the last locked month, the same month its hint names (F4)', async () => {
    const months = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) {
        // The shape GET /api/ledger/periods returns after a full-year close: twelve locked months, earliest first.
        return json(
          months.map((name, index) => ({
            id: `p${index + 1}`,
            name: `${name} 2026`,
            startDate: `2026-${String(index + 1).padStart(2, '0')}-01`,
            endDate: `2026-${String(index + 1).padStart(2, '0')}-28`,
            isLocked: true,
          })),
        );
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    const picker = (await screen.findByRole('combobox', { name: 'Period to reopen' })) as HTMLSelectElement;
    await waitFor(() => expect(picker.value).toBe('p12'));
    expect(picker.selectedOptions[0]?.textContent).toBe('December 2026');
    expect(screen.getByText(/For this period that is UNLOCK December 2026/)).toBeTruthy();
  });

  it('shows the error when the year reopen is refused (BG-144)', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/periods')) {
        return json([
          { id: 'p1', name: 'January 2026', startDate: '2026-01-01', endDate: '2026-01-31', isLocked: true },
        ]);
      }
      if (call.url.includes('/api/ledger/years/2026/reopen')) {
        return json({ error: 'The phrase did not match. Nothing was reopened.' }, 409);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Close the year' }));

    fireEvent.change(await screen.findByPlaceholderText('UNLOCK 2026'), { target: { value: 'UNLOCK 2026' } });
    fireEvent.change(screen.getByLabelText('Why reopen the year?'), { target: { value: 'Late bill' } });
    fireEvent.click(screen.getByRole('button', { name: 'Reopen the whole year' }));

    expect((await screen.findByRole('alert')).textContent).toContain('The phrase did not match');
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

  it('dates an audit row by the local day, not the UTC day', async () => {
    vi.stubEnv('TZ', 'America/Chicago');
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/ledger/audit')) {
        // 11:30 PM Dec 31 2025 in Chicago.
        return json([{ occurredAtUtc: '2026-01-01T05:30:00Z', action: 'Posted', details: 'owner' }]);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    await screen.findByText('No rows in this range.');
    fireEvent.click(screen.getByRole('tab', { name: 'Audit log' }));

    expect(await screen.findByText('Dec 31, 2025')).toBeTruthy();
    vi.unstubAllEnvs();
  });

  it('builds the CPA packet from the savedTo JSON, shows the path, and never creates a blob URL (BG-149)', async () => {
    const createObjectURL = watchObjectURL();
    // Simulate the WebView2 host bridge the Open folder button talks to.
    const postMessage = vi.fn();
    (window as unknown as { chrome: unknown }).chrome = { webview: { postMessage } };
    const savedTo = 'C:/Users/veere/Documents/TrueBalance/Exports/TrueBalance_CPA_Packet_2026.zip';
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('/api/exports/cpa-packet')) {
        return json({ savedTo, fileName: 'TrueBalance_CPA_Packet_2026.zip' });
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Build CPA packet' }));

    // Afterwards the screen names the full path the backend saved to.
    const status = await screen.findByRole('status');
    expect(status.textContent).toContain(`Saved to ${savedTo}`);
    expect(createObjectURL).not.toHaveBeenCalled();

    // The Open folder button asks the host to open the containing folder.
    fireEvent.click(screen.getByRole('button', { name: 'Open folder' }));
    expect(postMessage).toHaveBeenCalledWith({ type: 'tb-open-folder', path: savedTo });
    delete (window as unknown as { chrome?: unknown }).chrome;
  });

  it('shows where a report CSV export was saved and never calls URL.createObjectURL (BG-149)', async () => {
    const createObjectURL = watchObjectURL();
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('format=csv')) {
        return json({ savedTo: '/fake/path/file.csv', fileName: 'file.csv' });
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Download CSV' }));

    expect((await screen.findByRole('status')).textContent).toContain('Saved to /fake/path/file.csv');
    expect(createObjectURL).not.toHaveBeenCalled();
    expect(screen.getByRole('button', { name: 'Open folder' })).toBeTruthy();
  });

  it('shows the error when the export route fails (BG-149)', async () => {
    install((call) => {
      if (call.url.includes('/api/books/settings')) return settings();
      if (call.url.includes('format=json')) return emptyReport();
      if (call.url.includes('format=csv')) {
        return json({ error: 'The export could not be written. Nothing was saved.' }, 500);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ReportsScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Download CSV' }));

    expect((await screen.findByRole('alert')).textContent).toContain('The export could not be written');
    expect(screen.queryByRole('status')).toBeNull();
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
