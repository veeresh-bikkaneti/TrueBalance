import { act, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { LedgerScreen } from './LedgerScreen';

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

describe('LedgerScreen example panel', () => {
  it('shows the journal example, marked as never saved; it has no paper box to light', async () => {
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (url === '/api/ledger/accounts') return json([checking]);
      if (url === '/api/ledger/balances') return json([{ accountId: 'a1', code: '1010', name: 'Checking', balance: 0 }]);
      if (url === '/api/books/settings') return json(books);
      if (url === '/api/ledger/opening-balances') return json({ lines: [] });
      if (url.includes('/register')) return json({ accountId: 'a1', openingBalance: 0, rows: [] });
      return json({ error: 'unexpected' }, 500);
    }));
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    expect(screen.getByText('Example')).toBeTruthy();
    expect(screen.getByText('Never saved, never sent.')).toBeTruthy();
    expect(screen.getByText('Sample: bank service charge for the month')).toBeTruthy();
    act(() => screen.getByLabelText('Entry memo').focus());
    expect(document.querySelector('.is-lit')).toBeNull();
  });
});
