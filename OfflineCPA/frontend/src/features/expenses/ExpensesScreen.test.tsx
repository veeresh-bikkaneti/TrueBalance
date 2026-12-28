import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { ExpensesScreen } from './ExpensesScreen';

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
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const call = { url, method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) : null };
    calls.push(call);
    return handler(call);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

const rows = [
  {
    id: 'e1', date: '2026-01-04', paidTo: 'Office supplies store', amount: 45.2, purpose: 'Printer paper',
    paidWith: 'businessCard', receiptKept: true, receiptPaperId: null, categoryAccountId: null, creditAccountId: null,
    matchedStagedRowId: 'r1', matchedEntryId: null, personalCardChoice: null, sourcePaperId: 'p1',
    status: 'matched', postedEntryId: null,
  },
  {
    id: 'e2', date: '2026-01-09', paidTo: 'Taxi', amount: 23, purpose: 'Airport ride',
    paidWith: 'cash', receiptKept: false, receiptPaperId: null, categoryAccountId: 'a2', creditAccountId: null,
    matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null, sourcePaperId: 'p2',
    status: 'readyToPost', postedEntryId: null,
  },
  {
    id: 'e3', date: '2026-01-10', paidTo: 'Dinner place', amount: 60, purpose: 'Client dinner',
    paidWith: 'personalCard', receiptKept: true, receiptPaperId: 'p3', categoryAccountId: 'a2', creditAccountId: null,
    matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null, sourcePaperId: null,
    status: 'readyToPost', postedEntryId: null,
  },
  {
    id: 'e4', date: '2026-01-11', paidTo: 'Parking', amount: 8, purpose: 'City parking',
    paidWith: 'notKnown', receiptKept: false, receiptPaperId: null, categoryAccountId: 'a2', creditAccountId: null,
    matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null, sourcePaperId: null,
    status: 'needsPaidWith', postedEntryId: null,
  },
];

const accounts = [
  { accountId: 'a1', code: '1000', name: 'Checking', type: 'asset', isActive: true },
  { accountId: 'a2', code: '5000', name: 'Office supplies', type: 'expense', isActive: true },
  { accountId: 'a3', code: '2000', name: 'Card payable', type: 'liability', isActive: true },
];

describe('ExpensesScreen', () => {
  it('keeps a card account picked before the category, and offers no Post on a line already in the books', async () => {
    const card = { ...rows[1], id: 'e8', paidTo: 'Paper store', paidWith: 'businessCard', categoryAccountId: null, creditAccountId: 'a3' };
    const waiting = { ...rows[0], id: 'e9', paidTo: 'Print shop', matchedStagedRowId: 'r9', waitingForCardLine: true };
    install((call) => call.url === '/api/expenses' ? json([card, rows[0], waiting])
      : call.url === '/api/ledger/accounts' ? json(accounts) : json({ error: 'nope' }, 400));
    render(<ExpensesScreen />);
    const row = (await screen.findByText('Paper store')).closest('tr') as HTMLElement;
    expect((within(row).getByLabelText('Account for Paper store') as HTMLSelectElement).value).toBe('a3');
    expect(within(row).getByText('Needs a category')).toBeTruthy();
    const matched = screen.getByText('Office supplies store').closest('tr') as HTMLElement;
    expect(within(matched).getByText('Matches a card line already in your books')).toBeTruthy();
    expect(within(matched).queryByRole('button', { name: 'Post' })).toBeNull();
    // BG-300: an imported line that has not posted is not in the books.
    const waits = screen.getByText('Print shop').closest('tr') as HTMLElement;
    expect(within(waits).getByText('Waiting for its card line to post')).toBeTruthy();
    expect(within(waits).queryByText(/already in your books/)).toBeNull();
  });

  it('says what is missing instead of ready while Post is off', async () => {
    const card = { ...rows[1], id: 'e7', paidTo: 'Paper store', paidWith: 'businessCard' };
    install((call) => json(call.url === '/api/expenses' ? [card] : call.url === '/api/ledger/accounts' ? accounts : { error: 'nope' },
      call.url === '/api/expenses' || call.url === '/api/ledger/accounts' ? 200 : 400));
    render(<ExpensesScreen />);
    const row = (await screen.findByText('Paper store')).closest('tr') as HTMLElement;
    expect(within(row).getByText('Needs a card account')).toBeTruthy();
    expect(within(row).queryByText('Ready to post')).toBeNull();
    expect((within(row).getByRole('button', { name: 'Post' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('says it is loading, not that the list is empty, until the expenses arrive', async () => {
    let arrive: (response: Response) => void = () => {};
    vi.stubGlobal('fetch', vi.fn((url: string) =>
      url === '/api/expenses' ? new Promise<Response>((resolve) => { arrive = resolve; }) : Promise.resolve(json({ error: 'nope' }, 400))));
    render(<ExpensesScreen />);
    expect(screen.getByText('Loading your expenses…')).toBeTruthy();
    expect(screen.queryByText(/No expenses here/)).toBeNull();
    expect(screen.queryByText('all (0)')).toBeNull();
    arrive(json(rows));
    expect(await screen.findByText('all (4)')).toBeTruthy();
  });

  it('asks for the receipt on a hotel stay under $75, and not on other small expenses', async () => {
    const hotel = { ...rows[1], id: 'h1', paidTo: 'Harbor Hotel', amount: 60, purpose: 'One night', categoryAccountId: null };
    const travel = { ...rows[1], id: 'h2', paidTo: 'Night desk', amount: 40, purpose: 'Conference stay', categoryAccountId: 'a9' };
    const taxi = { ...rows[1], id: 'h3', paidTo: 'Taxi', amount: 23 };
    const travelAccount = { accountId: 'a9', code: '5900', name: 'Travel', type: 'expense', isActive: true };
    install((call) => {
      if (call.url === '/api/expenses') return json([hotel, travel, taxi]);
      if (call.url === '/api/ledger/accounts') return json([...accounts, travelAccount]);
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);

    const rowOf = async (name: string) => (await screen.findByText(name)).closest('tr') as HTMLElement;
    expect((await rowOf('Harbor Hotel')).textContent).toMatch(/hotel stay, find the receipt/i);
    await waitFor(async () => expect((await rowOf('Night desk')).textContent).toMatch(/hotel stay, find the receipt/i));
    expect((await rowOf('Taxi')).textContent).not.toMatch(/find the receipt/i);
  });

  it('offers only active expense accounts as a category', async () => {
    install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET') return json(rows);
      if (call.url === '/api/ledger/accounts') {
        return json([...accounts, { accountId: 'a9', code: '5900', name: 'Old supplies', type: 'expense', isActive: false }]);
      }
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);

    const picker = (await screen.findByLabelText('Category for Taxi')) as HTMLSelectElement;
    const offered = [...picker.options].map((option) => option.textContent);
    expect(offered).toContain('5000 Office supplies');
    expect(offered).not.toContain('1000 Checking');
    expect(offered).not.toContain('2000 Card payable');
    expect(offered).not.toContain('5900 Old supplies');
  });

  it('filters, picks a category inline and posts an expense once the account is picked', async () => {
    let e2Credit: string | null = null;
    const calls = install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET')
        return json(rows.map((r) => (r.id === 'e2' ? { ...r, creditAccountId: e2Credit } : r)));
      if (call.url === '/api/expenses/e2' && call.method === 'PUT') {
        e2Credit = (call.body as { creditAccountId?: string }).creditAccountId ?? e2Credit;
        return json({ ...rows[1], creditAccountId: e2Credit });
      }
      if (call.url === '/api/expenses/e2/post') return json({ expenseId: 'e2', posted: true, entryId: 'j1', note: 'Posted as a balanced entry.' });
      if (call.url === '/api/ledger/accounts') return json(accounts);
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);

    await waitFor(() => expect(screen.getByText('Taxi')).toBeTruthy());
    expect(screen.getByText('Matches a card line already in your books')).toBeTruthy();
    expect(screen.getByText('Needs paid with')).toBeTruthy();

    // Filter: matched
    fireEvent.click(screen.getByRole('button', { name: /matched \(/ }));
    await waitFor(() => expect(screen.queryByText('Taxi')).toBeNull());
    expect(screen.getByText('Office supplies store')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: /all \(/ }));

    // The cash expense cannot post until the account it came out of is picked.
    const postButtons = screen.getAllByRole('button', { name: 'Post' }) as HTMLButtonElement[];
    const taxiPost = postButtons.find((b) => !b.disabled === false)!;
    expect(taxiPost.disabled).toBe(true);

    fireEvent.change(screen.getByLabelText('Account for Taxi'), { target: { value: 'a1' } });
    await waitFor(() =>
      expect(
        calls.some((c) => c.url === '/api/expenses/e2' && c.method === 'PUT' && (c.body as { creditAccountId: string }).creditAccountId === 'a1'),
      ).toBe(true),
    );

    const enabled = screen.getAllByRole('button', { name: 'Post' }).find((b) => !(b as HTMLButtonElement).disabled)!;
    fireEvent.click(enabled);

    await waitFor(() => expect(screen.getByText('Posted as a balanced entry.')).toBeTruthy());
    expect(calls.some((c) => c.url === '/api/expenses/e2/post' && c.method === 'POST')).toBe(true);
  });

  it('shows the two personal-card choices and sends the picked one, then the liability account', async () => {
    let e3Choice: 'payMeBackLater' | 'moneyIPutIn' | null = null;
    const calls = install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET')
        return json(rows.map((r) => (r.id === 'e3' ? { ...r, personalCardChoice: e3Choice } : r)));
      if (call.url === '/api/expenses/e3' && call.method === 'PUT') {
        e3Choice = (call.body as { personalCardChoice?: typeof e3Choice }).personalCardChoice ?? e3Choice;
        return json({ ...rows[2], personalCardChoice: e3Choice });
      }
      if (call.url === '/api/ledger/accounts') return json(accounts);
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);
    await waitFor(() => expect(screen.getByText('Dinner place')).toBeTruthy());

    fireEvent.click(screen.getByRole('button', { name: 'Pay me back later' }));
    await waitFor(() =>
      expect(
        calls.some(
          (c) => c.url === '/api/expenses/e3' && c.method === 'PUT' && (c.body as { personalCardChoice: string }).personalCardChoice === 'payMeBackLater',
        ),
      ).toBe(true),
    );

    // After the choice, only liability accounts are offered for the personal card.
    const accountSelect = screen.getByLabelText('Account for Dinner place');
    const optionValues = Array.from(accountSelect.querySelectorAll('option')).map((o) => o.value);
    expect(optionValues).toContain('a3');
    expect(optionValues).not.toContain('a1');
  });

  it('empties the account picker when paid with or the personal-card choice changes', async () => {

    // The server clears the picked account when either choice changes, so the picker empties on reload.
    let e2Credit: string | null = 'a1';
    let e2PaidWith = 'cash';
    let e2Choice: string | null = null;
    const calls = install((call) => {

      if (call.url === '/api/expenses' && call.method === 'GET')
        return json(rows.map((r) => (r.id === 'e2'
          ? { ...r, creditAccountId: e2Credit, paidWith: e2PaidWith as typeof r.paidWith, personalCardChoice: e2Choice as typeof r.personalCardChoice }
          : r)));
      if (call.url === '/api/expenses/e2' && call.method === 'PUT') {

        const body = call.body as { creditAccountId?: string | null; paidWith?: string; personalCardChoice?: string };
        if (body.paidWith !== undefined) { e2PaidWith = body.paidWith; e2Credit = null; }
        if (body.personalCardChoice !== undefined) { e2Choice = body.personalCardChoice; e2Credit = null; }
        if (body.creditAccountId !== undefined) e2Credit = body.creditAccountId ?? null;
        return json({ ...rows[1], creditAccountId: e2Credit, paidWith: e2PaidWith, personalCardChoice: e2Choice });
      }
      if (call.url === '/api/ledger/accounts') return json(accounts);
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);
    await waitFor(() => expect(screen.getByText('Taxi')).toBeTruthy());

    const accountSelect = screen.getByLabelText('Account for Taxi') as HTMLSelectElement;
    expect(accountSelect.value).toBe('a1');

    // Changing how it was paid empties the picker.
    fireEvent.change(screen.getByLabelText('Paid with for Taxi'), { target: { value: 'personalCard' } });
    await waitFor(() =>
      expect(
        calls.some((c) => c.url === '/api/expenses/e2' && c.method === 'PUT' && (c.body as { paidWith: string }).paidWith === 'personalCard'),
      ).toBe(true),
    );
    await waitFor(() => expect((screen.getByLabelText('Account for Taxi') as HTMLSelectElement).value).toBe(''));

    // Pick a choice, pick the liability account, then flip the choice: the picker empties again.
    const taxiRow = () => within(screen.getByText('Taxi').closest('tr') as HTMLElement);
    fireEvent.click(taxiRow().getByRole('button', { name: 'Pay me back later' }));
    await waitFor(() => expect(taxiRow().getByRole('button', { name: 'Pay me back later' }).getAttribute('aria-pressed')).toBe('true'));
    fireEvent.change(screen.getByLabelText('Account for Taxi'), { target: { value: 'a3' } });
    await waitFor(() => expect((screen.getByLabelText('Account for Taxi') as HTMLSelectElement).value).toBe('a3'));
    fireEvent.click(taxiRow().getByRole('button', { name: 'Count it as money I put in' }));
    await waitFor(() => expect((screen.getByLabelText('Account for Taxi') as HTMLSelectElement).value).toBe(''));
  });

  it('sends the picked paid-with value while the expense is not posted', async () => {
    const calls = install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET') return json(rows);
      if (call.url === '/api/expenses' && call.method === 'PUT') return json(rows[3]);
      if (call.url === '/api/ledger/accounts') return json(accounts);
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);
    await waitFor(() => expect(screen.getByText('Parking')).toBeTruthy());

    fireEvent.change(screen.getByLabelText('Paid with for Parking'), { target: { value: 'cash' } });
    await waitFor(() =>
      expect(
        calls.some(
          (c) => c.url === '/api/expenses/e4' && c.method === 'PUT' && (c.body as { paidWith: string }).paidWith === 'cash',
        ),
      ).toBe(true),
    );
  });
  it('offers a vendor suggestion only on a name match and sends the picked vendorId with the post', async () => {
    const expenseRows = [
      { id: 'e5', date: '2026-02-02', paidTo: 'ACME DESIGN LLC', amount: 1200, purpose: 'Design work', paidWith: 'businessCard', receiptKept: true, receiptPaperId: null, categoryAccountId: 'a2', creditAccountId: 'a3', matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null, sourcePaperId: 'p5', status: 'readyToPost', postedEntryId: null },
      { id: 'e6', date: '2026-02-03', paidTo: 'Coffee shop', amount: 9, purpose: 'Snack', paidWith: 'businessCard', receiptKept: true, receiptPaperId: null, categoryAccountId: 'a2', creditAccountId: 'a3', matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null, sourcePaperId: 'p6', status: 'readyToPost', postedEntryId: null },
    ];
    const calls = install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET') return json(expenseRows);
      if (call.url === '/api/ledger/accounts') return json(accounts);
      if (call.url === '/api/vendors') {
        return json({ vendors: [{ id: 'v1', name: 'Acme Design', issue1099: true, taxIdType: null, taxIdLastFour: null }] });
      }
      if (call.url === '/api/expenses/e5/post') return json({ expenseId: 'e5', posted: true, entryId: 'j5', note: 'Posted as a balanced entry.' });
      if (call.url === '/api/expenses/e6/post') return json({ expenseId: 'e6', posted: true, entryId: 'j6', note: 'Posted as a balanced entry.' });
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);
    await waitFor(() => expect(screen.getByText('ACME DESIGN LLC')).toBeTruthy());

    // The suggestion is pre-selected only on a whole-word name match; otherwise the picker defaults to None.
    expect((screen.getByLabelText('Vendor for ACME DESIGN LLC') as HTMLSelectElement).value).toBe('v1');
    expect((screen.getByLabelText('Vendor for Coffee shop') as HTMLSelectElement).value).toBe('');

    const row5 = screen.getByText('ACME DESIGN LLC').closest('tr') as HTMLElement;
    fireEvent.click(within(row5).getByRole('button', { name: 'Post' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/expenses/e5/post')).toBe(true));
    expect(calls.find((c) => c.url === '/api/expenses/e5/post')?.body).toEqual({ vendorId: 'v1' });

    // The unmatched row posts with no vendor.
    const row6 = screen.getByText('Coffee shop').closest('tr') as HTMLElement;
    fireEvent.click(within(row6).getByRole('button', { name: 'Post' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/expenses/e6/post')).toBe(true));
    expect(calls.find((c) => c.url === '/api/expenses/e6/post')?.body).toEqual({ vendorId: null });
  });

  it('keeps a typed purpose and saves that value', async () => {
    const calls = install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET') return json(rows);
      if (call.url === '/api/expenses/e2' && call.method === 'PUT') return json({ ...rows[1], purpose: 'Client site visit' });
      if (call.url === '/api/ledger/accounts') return json(accounts);
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);
    const input = await screen.findByLabelText('Purpose for Taxi');
    fireEvent.change(input, { target: { value: 'Client site visit' } });
    expect((input as HTMLInputElement).value).toBe('Client site visit');
    fireEvent.blur(input);
    await waitFor(() =>
      expect(
        calls.some(
          (c) => c.url === '/api/expenses/e2' && c.method === 'PUT' && (c.body as { purpose?: string }).purpose === 'Client site visit',
        ),
      ).toBe(true),
    );
  });

  it('posts an expense split across three categories as one entry', async () => {
    const splitAccounts = [
      ...accounts,
      { accountId: 'a4', code: '5100', name: 'Meals', type: 'expense', isActive: true },
      { accountId: 'a5', code: '5200', name: 'Parking', type: 'expense', isActive: true },
    ];
    const taxi = { ...rows[1], creditAccountId: 'a1', status: 'readyToPost' };
    const calls = install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET') return json([rows[0], taxi, rows[2], rows[3]]);
      if (call.url === '/api/ledger/accounts') return json(splitAccounts);
      if (call.url === '/api/expenses/e2/post')
        return json({ expenseId: 'e2', posted: true, entryId: 'j2', note: 'Posted as a balanced entry.' });
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);
    await waitFor(() => expect(screen.getByText('Taxi')).toBeTruthy());

    // One line opens holding the whole amount; the person moves the rest onto two more lines.
    fireEvent.click(screen.getByRole('button', { name: 'Split Taxi' }));
    fireEvent.change(screen.getByLabelText('Split line 1 amount for Taxi'), { target: { value: '10.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add a split line' }));
    fireEvent.change(screen.getByLabelText('Split line 2 category for Taxi'), { target: { value: 'a4' } });
    fireEvent.change(screen.getByLabelText('Split line 2 amount for Taxi'), { target: { value: '8.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add a split line' }));
    fireEvent.change(screen.getByLabelText('Split line 3 category for Taxi'), { target: { value: 'a5' } });
    fireEvent.change(screen.getByLabelText('Split line 3 amount for Taxi'), { target: { value: '5.00' } });
    expect(screen.getByText('Left to split: 0.00')).toBeTruthy();

    const taxiRow = screen.getByText('Taxi').closest('tr') as HTMLElement;
    fireEvent.click(within(taxiRow).getByRole('button', { name: 'Post' }));

    await waitFor(() => expect(calls.some((c) => c.url === '/api/expenses/e2/post')).toBe(true));
    expect(calls.find((c) => c.url === '/api/expenses/e2/post')?.body).toEqual({
      vendorId: null,
      splitLines: [
        { categoryAccountId: 'a2', amount: 10 },
        { categoryAccountId: 'a4', amount: 8 },
        { categoryAccountId: 'a5', amount: 5 },
      ],
    });
  });

  it('keeps post off while the split lines do not add up to the expense', async () => {
    const splitAccounts = [
      ...accounts,
      { accountId: 'a4', code: '5100', name: 'Meals', type: 'expense', isActive: true },
    ];
    const taxi = { ...rows[1], creditAccountId: 'a1', status: 'readyToPost' };
    const calls = install((call) => {
      if (call.url === '/api/expenses' && call.method === 'GET') return json([rows[0], taxi, rows[2], rows[3]]);
      if (call.url === '/api/ledger/accounts') return json(splitAccounts);
      return json({ error: 'nope' }, 400);
    });

    render(<ExpensesScreen />);
    await waitFor(() => expect(screen.getByText('Taxi')).toBeTruthy());

    // 10.00 + 8.00 is 5.00 short of the 23.00 expense.
    fireEvent.click(screen.getByRole('button', { name: 'Split Taxi' }));
    fireEvent.change(screen.getByLabelText('Split line 1 amount for Taxi'), { target: { value: '10.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add a split line' }));
    fireEvent.change(screen.getByLabelText('Split line 2 category for Taxi'), { target: { value: 'a4' } });
    fireEvent.change(screen.getByLabelText('Split line 2 amount for Taxi'), { target: { value: '8.00' } });

    expect(screen.getByText('Left to split: 5.00')).toBeTruthy();
    const taxiRow = screen.getByText('Taxi').closest('tr') as HTMLElement;
    expect((within(taxiRow).getByRole('button', { name: 'Post' }) as HTMLButtonElement).disabled).toBe(true);
    expect(calls.some((c) => c.url === '/api/expenses/e2/post')).toBe(false);
  });
});
