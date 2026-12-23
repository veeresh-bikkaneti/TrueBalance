import { fireEvent, render, screen, waitFor } from '@testing-library/react';

import { afterEach, describe, expect, it, vi } from 'vitest';

import { PurgePanel } from './PurgePanel';
import { SettingsScreen } from './SettingsScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

const warning =
  'Keep tax records for as long as the IRS says they may be needed: often 3 years, and 6 or 7 years or indefinitely in some cases. Ask your CPA. Purged files cannot be recovered.';

// Two locked months of 2024, one open month, one locked month of 2025: the locked years are 2024 and 2025.
const periods = [
  { id: 'p1', name: 'January 2024', startDate: '2024-01-01', endDate: '2024-01-31', isLocked: true },
  { id: 'p2', name: 'February 2024', startDate: '2024-02-01', endDate: '2024-02-29', isLocked: true },
  { id: 'p3', name: 'March 2024', startDate: '2024-03-01', endDate: '2024-03-31', isLocked: false },
  { id: 'p4', name: 'January 2025', startDate: '2025-01-01', endDate: '2025-01-31', isLocked: true },
];

const preview2024 = {
  purged: false,
  deleted: 0,
  warning,
  year: 2024,
  count: 3,
  refused: [
    { documentId: 'd1', fileName: 'statement-jan.pdf', reason: 'A kept receipt still uses this file.' },
    { documentId: 'd2', fileName: 'scan-feb.pdf', reason: '1 line from this file is still waiting in Sort and post.' },
  ],
  lockedYears: [2024, 2025],
};

const preview2025 = {
  purged: false,
  deleted: 0,
  warning,
  year: 2025,
  count: 1,
  refused: [],
  lockedYears: [2024, 2025],
};

interface PurgeCall {
  url: string;
  body: { year?: number; confirm?: boolean };
}

function stubFetch(overrides: (call: PurgeCall) => Response | undefined) {
  const calls: PurgeCall[] = [];
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    if (String(url).startsWith('/api/ledger/periods')) return json(periods);
    if (String(url).startsWith('/api/vault/purge-originals')) {
      const call: PurgeCall = { url: String(url), body: JSON.parse(String(init?.body)) as PurgeCall['body'] };
      calls.push(call);
      const custom = overrides(call);
      if (custom) return custom;
      // The route answers a preview (confirm: false) with the result body and a 400 status.
      if (call.body.confirm === false) {
        return json(call.body.year === 2025 ? preview2025 : preview2024, 400);
      }
      return json({ ...preview2024, purged: true, deleted: 2 });
    }
    return json({ error: 'unexpected ' + url }, 500);
  });
  vi.stubGlobal('fetch', fetchMock);
  return { fetchMock, calls };
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('PurgePanel', () => {
  it('offers only the locked years and shows the preview: what would go, what stays linked, and the warning', async () => {
    stubFetch(() => undefined);
    render(<PurgePanel />);

    const select = await screen.findByLabelText('Year to purge');
    expect(screen.getByRole('option', { name: '2024' })).toBeTruthy();
    expect(screen.getByRole('option', { name: '2025' })).toBeTruthy();
    expect(screen.queryByRole('option', { name: '2023' })).toBeNull();
    expect((select as HTMLSelectElement).value).toBe('2024');

    // The oldest locked year is picked first, and its preview answers even on the route's 400 status.
    expect(await screen.findByText('3 original files from 2024 would be purged.')).toBeTruthy();
    expect(screen.getByText('statement-jan.pdf')).toBeTruthy();
    expect(screen.getByText('A kept receipt still uses this file.')).toBeTruthy();
    expect(screen.getByText('scan-feb.pdf')).toBeTruthy();
    expect(screen.getByText(/1 line from this file is still waiting in Sort and post/)).toBeTruthy();
    expect(screen.getByText(/Keep tax records for as long as the IRS says/)).toBeTruthy();
  });

  it('shows the empty sentence when no year is locked', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).startsWith('/api/ledger/periods')) {
        return json(periods.map((period) => ({ ...period, isLocked: false })));
      }
      return json({ error: 'unexpected ' + url }, 500);
    }));
    render(<PurgePanel />);

    expect(await screen.findByText("Lock a year first: only a locked year's originals can be purged.")).toBeTruthy();
    expect(screen.queryByLabelText('Year to purge')).toBeNull();
  });

  it('follows the year picked in the dropdown', async () => {
    stubFetch(() => undefined);
    render(<PurgePanel />);

    const select = await screen.findByLabelText('Year to purge');
    expect(await screen.findByText('3 original files from 2024 would be purged.')).toBeTruthy();

    fireEvent.change(select, { target: { value: '2025' } });

    expect(await screen.findByText('1 original file from 2025 would be purged.')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Purge 2025 originals' })).toBeTruthy();
    expect(screen.getByLabelText('Type 2025 to confirm')).toBeTruthy();
  });

  it('purges only after the year is typed, then shows the success banner and refreshes the preview', async () => {
    const { calls } = stubFetch(() => undefined);
    render(<PurgePanel />);

    expect(await screen.findByText('3 original files from 2024 would be purged.')).toBeTruthy();
    const button = screen.getByRole('button', { name: 'Purge 2024 originals' }) as HTMLButtonElement;
    expect(button.disabled).toBe(true);

    // A different year does not confirm.
    fireEvent.change(screen.getByLabelText('Type 2024 to confirm'), { target: { value: '2025' } });
    expect(button.disabled).toBe(true);

    fireEvent.change(screen.getByLabelText('Type 2024 to confirm'), { target: { value: '2024' } });
    expect(button.disabled).toBe(false);
    fireEvent.click(button);

    expect(await screen.findByText('Purged 2 original files from 2024. They cannot be recovered.')).toBeTruthy();
    const purgeCall = calls.find((call) => call.body.confirm === true);
    expect(purgeCall?.body).toEqual({ year: 2024, confirm: true });
    // The preview is asked again after the purge.
    await waitFor(() => expect(calls.filter((call) => call.body.confirm === false).length).toBeGreaterThanOrEqual(2));
  });

  it('shows the server plain sentence when the purge is refused', async () => {
    stubFetch((call) =>
      call.body.confirm === true
        ? json({ error: 'That year is not locked. Lock it before purging its originals.' }, 400)
        : undefined,
    );
    render(<PurgePanel />);

    expect(await screen.findByText('3 original files from 2024 would be purged.')).toBeTruthy();
    fireEvent.change(screen.getByLabelText('Type 2024 to confirm'), { target: { value: '2024' } });
    fireEvent.click(screen.getByRole('button', { name: 'Purge 2024 originals' }));

    expect((await screen.findByRole('alert')).textContent).toContain(
      'That year is not locked. Lock it before purging its originals.',
    );
  });

  it('shows the server plain sentence when the preview itself is refused', async () => {
    stubFetch((call) =>
      call.body.confirm === false
        ? json({ error: 'That year is not locked. Lock it before purging its originals.' }, 400)
        : undefined,
    );
    render(<PurgePanel />);

    expect((await screen.findByRole('alert')).textContent).toContain(
      'That year is not locked. Lock it before purging its originals.',
    );
    expect(screen.queryByText(/would be purged/)).toBeNull();
  });

  it('renders as the Purge tab of the Settings screen', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (String(url).startsWith('/api/network/attempts')) return json({ attempts: [], blockedCount: 0, allowedCount: 0 });
      if (String(url).startsWith('/api/ledger/periods')) return json(periods);
      if (String(url).startsWith('/api/vault/purge-originals')) return json(preview2024, 400);
      return json({ error: 'unexpected ' + url }, 500);
    }));
    render(<SettingsScreen />);

    fireEvent.click(screen.getByRole('tab', { name: 'Purge' }));

    expect(await screen.findByText('3 original files from 2024 would be purged.')).toBeTruthy();
    expect(screen.getByRole('tab', { name: 'Purge' }).getAttribute('aria-selected')).toBe('true');
  });
});
