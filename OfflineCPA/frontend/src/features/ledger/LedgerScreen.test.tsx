import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import wireEnums from '../../shared/wire-enums.json';
import { LedgerScreen } from './LedgerScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => {
  vi.unstubAllGlobals();
  window.sessionStorage.clear();
});

interface Call {
  url: string;
  method: string;
  body?: string;
}

function install(handler: (call: Call) => Response | Promise<Response>) {
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    return handler({ url, method: init?.method ?? 'GET', body: init?.body as string | undefined });
  }));
}

const books = {
  kinds: [],
  current: { kind: 'sole-proprietor', chartName: 'Books', accountCount: 1, taxYear: 2026, taxFormMap: null },
};

const checking = {
  accountId: 'a1', code: '1010', name: 'Checking', type: 'asset', isActive: true,
};

describe('LedgerScreen', () => {
  it('shows a loading state until the books answer', () => {
    install(() => new Promise(() => undefined));
    render(<LedgerScreen />);
    expect(screen.getByText('Loading the books.')).toBeTruthy();
  });

  it('says the books are empty when the chart has no accounts', async () => {
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json([]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    render(<LedgerScreen />);
    expect(await screen.findByText('Empty books: no accounts yet. Nothing to post.')).toBeTruthy();
  });

  it('shows an error from the API', async () => {
    install((call) => {
      if (call.url.startsWith('/api/ledger/')) return json({ error: 'Could not read the books.' }, 400);
      return json({ error: 'nope' }, 400);
    });
    render(<LedgerScreen />);
    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('Could not read the books.');
    expect(alert.textContent).toContain('Error.');
  });

  it('starts the journal form empty, with no pre-filled figures', async () => {
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/balances') return json([{ accountId: 'a1', code: '1010', name: 'Checking', balance: 0 }]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url.includes('/register')) return json({ accountId: 'a1', openingBalance: 0, rows: [] });
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    const post = screen.getByRole('button', { name: 'Post' }) as HTMLButtonElement;
    expect(post.disabled).toBe(true);
    expect(screen.queryByDisplayValue('25.00')).toBeNull();
    for (const input of screen.getAllByLabelText('Debit')) {
      expect((input as HTMLInputElement).value).toBe('');
    }
    for (const input of screen.getAllByLabelText('Credit')) {
      expect((input as HTMLInputElement).value).toBe('');
    }
    expect(screen.getByText(/Debits \$0\.00 · Credits \$0\.00 · Difference \$0\.00/)).toBeTruthy();
  });

  it('keeps Post disabled while the journal difference is not $0.00', async () => {
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/balances') return json([{ accountId: 'a1', code: '1010', name: 'Checking', balance: 0 }]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url.includes('/register')) return json({ accountId: 'a1', openingBalance: 0, rows: [] });
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    const post = screen.getByRole('button', { name: 'Post' }) as HTMLButtonElement;
    expect(post.disabled).toBe(true);
    fireEvent.change(screen.getAllByLabelText('Debit')[0], { target: { value: '25.00' } });
    expect(screen.getByText(/Difference \$25\.00/)).toBeTruthy();
    expect(screen.getByText(/Post stays off until valid and the difference is \$0\.00/)).toBeTruthy();
    expect(post.disabled).toBe(true);
  });

  it('shows the year on an opening date before the book year', async () => {
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json([]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Opening balances' }));
    const entry = await screen.findByLabelText('Entry date') as HTMLInputElement;
    expect(entry.type).toBe('text');
    expect(entry.value).toBe('Dec 31, 2025');
    expect(screen.getByText(/dated Dec 31, 2025/)).toBeTruthy();
    expect(document.querySelector('input[type="date"]')).toBeNull();
    expect(screen.queryByText('2025-12-31')).toBeNull();
  });

  it('posts a manual entry without a period id, so the server picks the period', async () => {
    const sent: string[] = [];
    const sales = { accountId: 'a2', code: '4000', name: 'Sales', type: 'revenue', isActive: true };
    install((call) => {
      if (call.url === '/api/ledger/entries' && call.method === 'POST') {
        sent.push(call.body ?? '');
        return json({ id: 'e1' });
      }
      if (call.url === '/api/ledger/entries/e1/post') return json({ id: 'e1' });
      if (call.url === '/api/ledger/accounts') return json([checking, sales]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url.includes('/register')) return json({ accountId: 'a1', openingBalance: 0, rows: [] });
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    fireEvent.change(screen.getByPlaceholderText('Jan 3'), { target: { value: 'Mar 5' } });
    const accounts = screen.getAllByLabelText('Account');
    fireEvent.change(accounts[0], { target: { value: 'a1' } });
    fireEvent.change(accounts[1], { target: { value: 'a2' } });
    fireEvent.change(screen.getAllByLabelText('Debit')[0], { target: { value: '25.00' } });
    fireEvent.change(screen.getAllByLabelText('Debit')[1], { target: { value: '' } });
    fireEvent.change(screen.getAllByLabelText('Credit')[0], { target: { value: '' } });
    fireEvent.change(screen.getAllByLabelText('Credit')[1], { target: { value: '25.00' } });
    fireEvent.change(screen.getByLabelText('Entry memo'), { target: { value: 'March sale' } });
    fireEvent.change(screen.getByLabelText('Reference (source document)'), { target: { value: 'Receipt 7' } });
    fireEvent.click(screen.getByRole('button', { name: 'Post' }));

    await vi.waitFor(() => expect(sent).toHaveLength(1));
    const body = JSON.parse(sent[0]) as Record<string, unknown>;
    expect(body).not.toHaveProperty('periodId');
    expect(body.date).toBe('2026-03-05');
    expect(body.memo).toBe('March sale');
    expect(body.reference).toBe('Receipt 7');
    // TD-161: each line says which column was typed, so the server can refuse a negative.
    expect(body.lines).toEqual([
      { accountId: 'a1', debit: 25, credit: 0, memo: null },
      { accountId: 'a2', debit: 0, credit: 25, memo: null },
    ]);
  });

  it('searches memo and reference together, spaces included', async () => {
    const urls: string[] = [];
    install((call) => {
      urls.push(call.url);
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      if (call.url.startsWith('/api/ledger/entries/search')) return json([]);
      return json({ accountId: 'a1', openingBalance: 0, rows: [] });
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Register' }));
    const box = screen.getByPlaceholderText('Payee, memo, or reference');
    fireEvent.change(box, { target: { value: 'Pay stub 01' } });
    fireEvent.click(screen.getByRole('button', { name: 'Find' }));
    await vi.waitFor(() => expect(urls).toContain('/api/ledger/entries/search?text=Pay+stub+01'));
  });

  it('sends the date, amount and account filters with a search', async () => {
    const urls: string[] = [];
    install((call) => {
      urls.push(call.url);
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      if (call.url.startsWith('/api/ledger/entries/search')) return json([]);
      return json({ accountId: 'a1', openingBalance: 0, rows: [] });
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Register' }));
    fireEvent.change(screen.getByLabelText('From date'), { target: { value: 'Mar 1' } });
    fireEvent.change(screen.getByLabelText('To date'), { target: { value: 'Mar 31' } });
    fireEvent.change(screen.getByLabelText('Exact amount'), { target: { value: '$1,200.50' } });
    fireEvent.change(screen.getByLabelText('In account'), { target: { value: 'a1' } });
    fireEvent.click(screen.getByRole('button', { name: 'Find' }));
    await vi.waitFor(() => expect(urls).toContain(
      '/api/ledger/entries/search?from=2026-03-01&to=2026-03-31&amount=1200.5&accountId=a1'));
  });

  it('refuses a filter it cannot read instead of searching without it', async () => {
    const urls: string[] = [];
    install((call) => {
      urls.push(call.url);
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ accountId: 'a1', openingBalance: 0, rows: [] });
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Register' }));
    fireEvent.change(screen.getByLabelText('From date'), { target: { value: 'soon' } });
    fireEvent.click(screen.getByRole('button', { name: 'Find' }));
    expect((await screen.findByRole('alert')).textContent).toContain('Type dates like Jan 3');
    expect(urls.some((url) => url.includes('/search'))).toBe(false);
  });

  it('posts a reversal on the date the user types', async () => {
    const sent: string[] = [];
    const row = { date: '2026-03-05', reference: 'R-1', memo: 'Rent', debit: null, credit: 10, balance: -10, entryId: 'e9', reversesEntryId: null };
    install((call) => {
      if (call.url === '/api/ledger/entries/e9/reverse') {
        sent.push(call.body ?? '');
        return json({ id: 'r1' });
      }
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ accountId: 'a1', openingBalance: 0, rows: [row] });
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Register' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Reverse entry' }));
    const date = screen.getByLabelText('Reversal date') as HTMLInputElement;
    expect(date.value).toBe('Mar 5');
    fireEvent.change(date, { target: { value: 'Apr 1' } });
    fireEvent.change(screen.getByLabelText('Reason'), { target: { value: 'Wrong month' } });
    // BG-133: the row's button opens the panel ("Reverse entry") and the panel's posts it.
    fireEvent.click(screen.getByRole('button', { name: 'Confirm reversal' }));
    await vi.waitFor(() => expect(sent).toHaveLength(1));
    expect(JSON.parse(sent[0])).toEqual({ reversalDate: '2026-04-01', memo: 'Wrong month' });
  });

  it('loads the posted opening figures, signs as typed', async () => {
    const card = { accountId: 'a2', code: '2300', name: 'Card', type: 'liability', isActive: true };
    install((call) => {
      if (call.url === '/api/ledger/opening-balances') {
        return json({ lines: [{ accountId: 'a1', amount: -40 }, { accountId: 'a2', amount: -25.5 }] });
      }
      if (call.url === '/api/ledger/accounts') return json([checking, card]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      return json({ accountId: 'a1', openingBalance: 0, rows: [] });
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Opening balances' }));
    expect((screen.getByLabelText('Amount for Checking') as HTMLInputElement).value).toBe('-40.00');
    expect((screen.getByLabelText('Amount for Card') as HTMLInputElement).value).toBe('25.50');
  });

  // BG-203: a minus amount is a credit balance. The form says so in words and asks the person to
  // confirm it, instead of flipping the sign quietly and posting the opposite entry.
  it('asks the person to confirm a negative opening balance is a credit balance', async () => {
    const card = { accountId: 'a2', code: '2300', name: 'Card', type: 'liability', isActive: true };
    const equity = { accountId: 'a3', code: '3000', name: 'Opening balance equity', type: 'equity', isActive: true };
    install((call) => {
      if (call.url === '/api/ledger/opening-balances' && call.method === 'GET') return json({ lines: [] });
      if (call.url === '/api/ledger/accounts') return json([checking, card, equity]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url === '/api/ledger/opening-balances' && call.method === 'POST') return json({ lines: [] });
      return json({ id: 'e1', openingBalance: 0, rows: [] });
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Opening balances' }));

    const post = () => screen.getByRole('button', { name: 'Post opening balances' }) as HTMLButtonElement;

    // An ordinary balance posts straight away.
    fireEvent.change(await screen.findByLabelText('Amount for Checking'), { target: { value: '500' } });
    fireEvent.change(screen.getByLabelText('Amount for Card'), { target: { value: '200' } });
    expect(post().disabled).toBe(false);

    // A minus amount is named as a credit balance and Post waits for the confirmation.
    fireEvent.change(screen.getByLabelText('Amount for Checking'), { target: { value: '-500' } });
    expect(await screen.findByText(/A minus amount means that account starts with a credit balance/)).toBeTruthy();
    expect(post().disabled).toBe(true);

    fireEvent.click(screen.getByLabelText(/Yes, .*credit balance/));
    expect(post().disabled).toBe(false);

    // Changing an amount asks again rather than carrying the old yes forward.
    fireEvent.change(screen.getByLabelText('Amount for Card'), { target: { value: '300' } });
    expect(post().disabled).toBe(true);
  });

  // BG-183: a prior-year date into an unlocked year is allowed, but the form says
  // which year the entry posts to before Post.
  it('says "This posts to 2025" before Post when the journal date is in a prior year', async () => {
    const sales = { accountId: 'a2', code: '4000', name: 'Sales', type: 'revenue', isActive: true };
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json([checking, sales]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url.includes('/register')) return json({ accountId: 'a1', openingBalance: 0, rows: [] });
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));

    // The book year is 2026; a 2025 date is allowed but must be named before Post.
    fireEvent.change(await screen.findByPlaceholderText('Jan 3'), { target: { value: 'Dec 31, 2025' } });
    expect(await screen.findByText('This posts to 2025')).toBeTruthy();

    // A date inside the book year shows no such warning.
    fireEvent.change(screen.getByPlaceholderText('Jan 3'), { target: { value: 'Jan 31, 2026' } });
    expect(screen.queryByText('This posts to 2025')).toBeNull();
    expect(screen.queryByText(/This posts to/)).toBeNull();
  });

  it('accepts an ISO date in the journal date field', async () => {
    const sales = { accountId: 'a2', code: '4000', name: 'Sales', type: 'revenue', isActive: true };
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json([checking, sales]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url.includes('/register')) return json({ accountId: 'a1', openingBalance: 0, rows: [] });
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    fireEvent.change(await screen.findByPlaceholderText('Jan 3'), { target: { value: '2026-01-31' } });
    const accounts = screen.getAllByLabelText('Account');
    fireEvent.change(accounts[0], { target: { value: 'a1' } });
    fireEvent.change(accounts[1], { target: { value: 'a2' } });
    fireEvent.change(screen.getAllByLabelText('Debit')[0], { target: { value: '25.00' } });
    fireEvent.change(screen.getAllByLabelText('Credit')[1], { target: { value: '25.00' } });
    const post = screen.getByRole('button', { name: 'Post' }) as HTMLButtonElement;
    expect(post.disabled).toBe(false);
    expect(screen.queryByText(/Use a date like/)).toBeNull();
  });

  it('shows a hint next to the date when the typed date cannot be read', async () => {
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url.includes('/register')) return json({ accountId: 'a1', openingBalance: 0, rows: [] });
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    const date = await screen.findByPlaceholderText('Jan 3');
    expect(screen.queryByText(/Use a date like Jan 31 2026 or 2026-01-31/)).toBeNull();
    fireEvent.change(date, { target: { value: 'not a date' } });
    expect(screen.getByText(/Use a date like Jan 31 2026 or 2026-01-31/)).toBeTruthy();
    expect((screen.getByRole('button', { name: 'Post' }) as HTMLButtonElement).disabled).toBe(true);
    fireEvent.change(date, { target: { value: '2026-01-31' } });
    expect(screen.queryByText(/Use a date like/)).toBeNull();
  });

  it('keeps a typed journal draft across an unmount and remount', async () => {
    install((call) => {
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url.includes('/register')) return json({ accountId: 'a1', openingBalance: 0, rows: [] });
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    const first = render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    fireEvent.change(await screen.findByLabelText('Entry memo'), { target: { value: 'March sale' } });
    fireEvent.change(screen.getByPlaceholderText('Jan 3'), { target: { value: 'Mar 5' } });
    fireEvent.change(screen.getAllByLabelText('Debit')[0], { target: { value: '25.00' } });
    first.unmount();

    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    expect((await screen.findByLabelText('Entry memo') as HTMLInputElement).value).toBe('March sale');
    expect((screen.getByPlaceholderText('Jan 3') as HTMLInputElement).value).toBe('Mar 5');
    expect((screen.getAllByLabelText('Debit')[0] as HTMLInputElement).value).toBe('25.00');
  });

  it('clears the saved draft after a successful post', async () => {
    const sent: string[] = [];
    const sales = { accountId: 'a2', code: '4000', name: 'Sales', type: 'revenue', isActive: true };
    install((call) => {
      if (call.url === '/api/ledger/entries' && call.method === 'POST') {
        sent.push(call.body ?? '');
        return json({ id: 'e1' });
      }
      if (call.url === '/api/ledger/entries/e1/post') return json({ id: 'e1' });
      if (call.url === '/api/ledger/accounts') return json([checking, sales]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url.includes('/register')) return json({ accountId: 'a1', openingBalance: 0, rows: [] });
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    const first = render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    fireEvent.change(await screen.findByPlaceholderText('Jan 3'), { target: { value: 'Mar 5' } });
    const accounts = screen.getAllByLabelText('Account');
    fireEvent.change(accounts[0], { target: { value: 'a1' } });
    fireEvent.change(accounts[1], { target: { value: 'a2' } });
    fireEvent.change(screen.getAllByLabelText('Debit')[0], { target: { value: '25.00' } });
    fireEvent.change(screen.getAllByLabelText('Credit')[1], { target: { value: '25.00' } });
    fireEvent.change(screen.getByLabelText('Entry memo'), { target: { value: 'March sale' } });
    await vi.waitFor(() => expect(window.sessionStorage.getItem('truebalance.journal.draft')).not.toBeNull());

    fireEvent.click(screen.getByRole('button', { name: 'Post' }));
    await vi.waitFor(() => expect(sent).toHaveLength(1));
    await vi.waitFor(() => expect(window.sessionStorage.getItem('truebalance.journal.draft')).toBeNull());

    first.unmount();
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Journal entry' }));
    expect((await screen.findByLabelText('Entry memo') as HTMLInputElement).value).toBe('');
    expect((screen.getByPlaceholderText('Jan 3') as HTMLInputElement).value).toBe('');
    for (const input of screen.getAllByLabelText('Debit')) {
      expect((input as HTMLInputElement).value).toBe('');
    }
    for (const input of screen.getAllByLabelText('Credit')) {
      expect((input as HTMLInputElement).value).toBe('');
    }
  });
});

describe('Add account', () => {
  it('saves the account and says so, and warns when the code is taken', async () => {
    let sent = '';
    install((call) => {
      if (call.url === '/api/ledger/accounts' && call.method === 'POST') {
        sent = call.body ?? '';
        return json({ ...checking, accountId: 'a2', code: '1020', name: 'Savings' });
      }
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/tax-lines') return json([{ id: 'A-1', label: 'Office expense' }]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ accountId: 'a1', lines: [] });
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Add account' }));

    fireEvent.change(screen.getByLabelText('Code'), { target: { value: '1010' } });
    expect(screen.getByText('Code 1010 is already used by Checking. Pick another code.')).toBeTruthy();

    fireEvent.change(screen.getByLabelText('Code'), { target: { value: '1020' } });
    fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Savings' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save account' }));

    expect(await screen.findByText('Added 1020 Savings.')).toBeTruthy();
    expect(JSON.parse(sent)).toEqual({ code: '1020', name: 'Savings', type: 'asset', taxLineId: '' });

    fireEvent.change(screen.getByLabelText('Type'), { target: { value: 'expense' } });
    fireEvent.change(screen.getByLabelText('Code'), { target: { value: '6000' } });
    fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Supplies' } });
    const saveButton = screen.getByRole('button', { name: 'Save account' }) as HTMLButtonElement;
    expect(saveButton.disabled).toBe(true);
    fireEvent.change(await screen.findByLabelText('Tax line'), { target: { value: 'A-1' } });
    expect(saveButton.disabled).toBe(false);
  });

  it('posts only the wire-contract type values (BG-235)', async () => {
    // BG-235: the screen posts the type camelCase and the backend once refused it because its
    // check was case-sensitive. The shared fixture is the one enum naming policy for the wire
    // (BG-134), so the option values and the posted body are pinned to it here: a casing drift
    // on either side of the wire now fails a test instead of reaching a person.
    let sent = '';
    install((call) => {
      if (call.url === '/api/ledger/accounts' && call.method === 'POST') {
        sent = call.body ?? '';
        return json({ ...checking, accountId: 'a2', code: '1020', name: 'Savings' });
      }
      if (call.url === '/api/ledger/accounts') return json([checking]);
      if (call.url === '/api/ledger/tax-lines') return json([]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ accountId: 'a1', lines: [] });
    });
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Add account' }));

    const wireTypes = (wireEnums as { AccountType: string[] }).AccountType;
    const options = Array.from(screen.getByLabelText('Type').querySelectorAll('option')).map((option) => option.value);
    expect(options.sort()).toEqual([...wireTypes].sort());

    fireEvent.change(screen.getByLabelText('Code'), { target: { value: '1020' } });
    fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Savings' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save account' }));

    expect(await screen.findByText('Added 1020 Savings.')).toBeTruthy();
    const body = JSON.parse(sent) as { type: string };
    expect(wireTypes).toContain(body.type);
  });
});

describe('LedgerScreen, the register fixes v1.0.2 lands (BG-133)', () => {
  const sales = { accountId: 'a2', code: '4000', name: 'Sales', type: 'revenue', isActive: true };
  const row = {
    entryId: 'e1', date: '2026-03-05', reference: 'Invoice 7', memo: 'March sale',
    debit: 25, credit: 0, balance: 25, reversesEntryId: null,
  };

  function registerHandler(rows: unknown[]) {
    const reads: string[] = [];
    install((call) => {
      if (call.url === '/api/ledger/entries' && call.method === 'POST') return json({ id: 'e2' });
      if (call.url === '/api/ledger/entries/e2/post') return json({ id: 'e2' });
      if (call.url === '/api/ledger/accounts') return json([checking, sales]);
      if (call.url === '/api/ledger/balances') return json([]);
      if (call.url === '/api/books/settings') return json(books);
      if (call.url.includes('/register')) {
        reads.push(call.url);
        return json({ accountId: 'a1', openingBalance: 0, rows });
      }
      if (call.url === '/api/ledger/opening-balances') return json({ lines: [] });
      return json({ error: 'unexpected' }, 500);
    });
    return reads;
  }

  it('shows the new row after a post without picking the account again', async () => {
    // The register is read again after the post, so the row a person just posted is on screen.
    const reads = registerHandler([row]);
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Register' }));
    await screen.findByText('Invoice 7');
    const before = reads.length;

    fireEvent.click(screen.getByRole('tab', { name: 'Journal entry' }));
    fireEvent.change(screen.getByPlaceholderText('Jan 3'), { target: { value: 'Mar 6' } });
    const accounts = screen.getAllByLabelText('Account');
    fireEvent.change(accounts[0], { target: { value: 'a1' } });
    fireEvent.change(accounts[1], { target: { value: 'a2' } });
    fireEvent.change(screen.getAllByLabelText('Debit')[0], { target: { value: '30.00' } });
    fireEvent.change(screen.getAllByLabelText('Debit')[1], { target: { value: '' } });
    fireEvent.change(screen.getAllByLabelText('Credit')[0], { target: { value: '' } });
    fireEvent.change(screen.getAllByLabelText('Credit')[1], { target: { value: '30.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Post' }));

    await vi.waitFor(() => expect(reads.length).toBeGreaterThan(before));
  });

  it('clears the reason pill as soon as a reason is typed', async () => {
    registerHandler([row]);
    render(<LedgerScreen />);
    fireEvent.click(await screen.findByRole('tab', { name: 'Register' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Reverse entry' }));

    expect(screen.getByText('Reason required')).toBeTruthy();
    const confirm = screen.getByRole('button', { name: 'Confirm reversal' }) as HTMLButtonElement;
    expect(confirm.disabled).toBe(true);

    fireEvent.change(screen.getByLabelText('Reason'), { target: { value: 'Wrong month' } });

    expect(screen.queryByText('Reason required')).toBeNull();
    expect(confirm.disabled).toBe(false);
  });
});
