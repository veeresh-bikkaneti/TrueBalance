import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { LedgerScreen } from './LedgerScreen';

// 2027-01-01T05:30Z is Dec 31 2026 11:30 PM in Chicago; 06:30Z is Jan 1 2027 12:30 AM.
// A UTC machine would print the UTC clock, so these assertions fail there.
vi.stubEnv('TZ', 'America/Chicago');

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
  window.sessionStorage.clear();
});

const books = {
  kinds: [],
  current: { kind: 'sole-proprietor', chartName: 'Books', accountCount: 1, taxYear: 2026, taxFormMap: null },
};

const checking = { accountId: 'a1', code: '1010', name: 'Checking', type: 'asset', isActive: true };

const register = {
  accountId: 'a1',
  openingBalance: 0,
  rows: [
    { date: '2026-12-31', reference: null, memo: 'Late posting', debit: 5, credit: null, balance: 5, entryId: 'e1', reversesEntryId: null, postedAtUtc: '2027-01-01T05:30:00Z' },
    { date: '2026-12-31', reference: null, memo: 'Early posting', debit: 7, credit: null, balance: 12, entryId: 'e2', reversesEntryId: null, postedAtUtc: '2027-01-01T06:30:00Z' },
  ],
};

describe('LedgerScreen posted-at times', () => {
  it('shows the posted time in this PC local time, not UTC', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (url === '/api/ledger/accounts') return json([checking]);
      if (url === '/api/ledger/balances') return json([]);
      if (url === '/api/books/settings') return json(books);
      if (url === '/api/ledger/opening-balances') return json({ lines: [] });
      if (url === '/api/ledger/accounts/a1/register') return json(register);
      return json([]);
    }));
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Register' }));
    expect(await screen.findByText('Dec 31 2026, 11:30 PM')).toBeTruthy();
    expect(await screen.findByText('Jan 1 2027, 12:30 AM')).toBeTruthy();
  });
});
