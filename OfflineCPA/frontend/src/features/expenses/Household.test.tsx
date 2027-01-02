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

// Shapes copied from the routes' own JSON.
const settings = (kind: string) => ({ kinds: [], current: { kind, taxYear: 2026, businessName: '' } });

const expense = {
  id: 'x1', date: '2026-03-02', paidTo: 'Sample clinic', amount: 300, purpose: '', paidWith: 'debitOrBank',
  receiptKept: false, receiptPaperId: null, categoryAccountId: 'health', creditAccountId: 'bank',
  matchedStagedRowId: null, matchedEntryId: null, personalCardChoice: null, sourcePaperId: 'p1',
  status: 'readyToPost', postedEntryId: null, waitingForCardLine: false, insuranceAnswer: 'none', purposeRequired: false,
};

const accounts = [
  { accountId: 'bank', code: '1000', name: 'Checking Account', type: 'asset', isActive: true },
  { accountId: 'card', code: '2000', name: 'Credit Card', type: 'liability', isActive: true },
  { accountId: 'pay', code: '4000', name: 'Salary and Wages', type: 'revenue', isActive: true },
  { accountId: 'health', code: '5400', name: 'Healthcare', type: 'expense', isActive: true },
];

const candidate = { entryId: 'en1', date: '2026-03-02', accountName: 'Salary and Wages', amount: 450, memo: 'Sample payer' };

const DELETED = 'Expense deleted. A reversing entry took it back out of your books.';

function install(kind: string, row: object = expense, moneyIn: () => Response = () => json({ entryId: 'new1' }),
  details: () => Response = () => json({ ...row, postedEntryId: 'e2' })) {
  let gone = false;
  const calls: Call[] = [];
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    const call = { url, method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) : null };
    calls.push(call);
    if (url === '/api/books/settings') return json(settings(kind));
    if (url === '/api/expenses') return json(gone ? [] : [row]);
    if (url === '/api/ledger/accounts') return json(accounts);
    if (url === '/api/money-in') return moneyIn();
    if (url.startsWith('/api/links/candidates')) return json([candidate]);
    if (url === '/api/expenses/x1/details') return details();
    if (call.method === 'DELETE') { gone = true; return json({ expenseId: 'x1', reversed: true, note: DELETED }); }
    if (url === '/api/expenses/x1/post') return json({ expenseId: 'x1', posted: true, entryId: 'e', note: '' });
    if (url === '/api/expenses/x1' || url === '/api/expenses/x1/insurance') return json(row);
    return json({ error: 'nope' }, 400);
  }));
  return calls;
}

const rowOf = async (name: string) => (await screen.findByText(name)).closest('tr') as HTMLElement;

async function fillMoneyIn(amount: string) {
  fireEvent.click(await screen.findByRole('button', { name: 'Add money in' }));
  fireEvent.change(screen.getByLabelText('Date'), { target: { value: '2026-03-02' } });
  fireEvent.change(screen.getByLabelText('Received from'), { target: { value: 'Sample payer' } });
  fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: amount } });
  fireEvent.change(screen.getByLabelText('Into'), { target: { value: 'bank' } });
  fireEvent.change(screen.getByLabelText('Category'), { target: { value: 'pay' } });
}

describe('Expenses in household books', () => {
  it('asks for no purpose, offers no personal card, and posts', async () => {
    const calls = install('household');
    render(<ExpensesScreen />);
    await screen.findByRole('button', { name: 'Add money in' });
    const row = await rowOf('Sample clinic');
    expect(screen.queryByText('Purpose')).toBeNull();
    expect(screen.queryByText('Vendor (for 1099)')).toBeNull();
    expect(screen.queryByLabelText('Date')).toBeNull();
    const paid = within(row).getByLabelText('Paid with for Sample clinic') as HTMLSelectElement;
    expect([...paid.options].map((o) => o.text)).toEqual(['Not known', 'Debit or bank', 'Credit Card', 'Cash']);
    expect(within(row).getByText('Ready to post')).toBeTruthy();
    fireEvent.click(within(row).getByRole('button', { name: 'Post' }));
    await screen.findByText('Posted as a balanced entry.');
    expect(calls.find((c) => c.url === '/api/expenses/x1/post')?.body).toEqual({ vendorId: null });
  });

  it('keeps the purpose rule in business books, with debit offered', async () => {
    install('sole-proprietor', { ...expense, purposeRequired: true });
    render(<ExpensesScreen />);
    const row = await rowOf('Sample clinic');
    expect(within(row).getByText('Needs a purpose')).toBeTruthy();
    expect((within(row).getByRole('button', { name: 'Post' }) as HTMLButtonElement).disabled).toBe(true);
    expect(within(row).getByRole('option', { name: 'Debit or bank' })).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Add money in' })).toBeNull();
    expect(within(row).queryByText('Reimbursed by insurance?')).toBeNull();
  });

  it('records money in once on a double click', async () => {
    const calls = install('household');
    render(<ExpensesScreen />);
    await fillMoneyIn('300.00');
    const save = screen.getByRole('button', { name: 'Save money in' });
    fireEvent.click(save);
    expect((await screen.findByRole('alert')).textContent).toBe('Choose how to record this one.');
    expect(calls.some((c) => c.url === '/api/money-in')).toBe(false);
    expect(document.activeElement).toBe(screen.getByLabelText('Date'));
    fireEvent.click(screen.getByLabelText('Post new entry'));
    fireEvent.click(save);
    fireEvent.click(save);
    await screen.findByText('Posted as a balanced entry.');
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Add money in' }));
    const posts = calls.filter((c) => c.url === '/api/money-in');
    expect(posts).toHaveLength(1);
    expect(posts[0].body).toEqual({
      date: '2026-03-02', receivedFrom: 'Sample payer', amount: 300, intoAccountId: 'bank', categoryAccountId: 'pay',
      entry: { mode: 'new' },
    });
  });

  it('links money in to an entry already in books, and shows the server refusal', async () => {
    const calls = install('household', expense, () => json({ error: 'That entry is filed under Other Income.' }, 400));
    render(<ExpensesScreen />);
    await fillMoneyIn('450');
    expect(calls.some((c) => c.url.startsWith('/api/links/'))).toBe(false);
    fireEvent.click(screen.getByLabelText('Use an entry already in books'));
    await screen.findByRole('option', { name: /Salary and Wages, 450\.00/ });
    fireEvent.change(screen.getByLabelText(/Entry already in books/), { target: { value: 'en1' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save money in' }));
    expect((await screen.findByRole('alert')).textContent).toBe('That entry is filed under Other Income.');
    expect(calls.find((c) => c.url === '/api/money-in')?.body).toMatchObject({ entry: { mode: 'existing', entryId: 'en1' } });
    expect(calls.some((c) => c.url === '/api/links/candidates?accountId=bank&amount=450&date=2026-03-02')).toBe(true);
  });

  it('asks about insurance on Healthcare and links the deposit as a tag', async () => {
    const calls = install('household', { ...expense, status: 'posted', insuranceAnswer: 'yes' });
    render(<ExpensesScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Link the insurance deposit' }));
    fireEvent.change(screen.getByLabelText('Deposit went into'), { target: { value: 'bank' } });
    fireEvent.change(screen.getByLabelText('Deposit date'), { target: { value: '2026-03-09' } });
    await screen.findByRole('option', { name: /Salary and Wages/ });
    fireEvent.change(screen.getByLabelText(/Entry already in books/), { target: { value: 'en1' } });
    fireEvent.click(screen.getByRole('button', { name: 'Link deposit' }));
    await screen.findByText('Deposit linked: it lowers Healthcare.');
    expect(calls.some((c) => c.url.endsWith('&date=2026-03-09&role=tag'))).toBe(true);
    expect(calls.find((c) => c.url === '/api/expenses/x1/insurance')?.body).toEqual({ depositEntryId: 'en1' });
    fireEvent.click(screen.getByRole('button', { name: 'No' }));
    await waitFor(() => expect(calls.find((c) => c.method === 'PATCH')?.body).toEqual({ insuranceAnswer: 'no' }));
  });

  it('shows the linked insurance deposit instead of asking for one', async () => {
    install('household', {
      ...expense, status: 'posted', insuranceAnswer: 'yes',
      insuranceDeposit: { entryId: 'en1', date: '2026-03-09', amount: 120 },
    });
    render(<ExpensesScreen />);
    const row = await rowOf('Sample clinic');
    expect(within(row).getByText(/Insurance deposit linked: Mar 9 2026, \$120\.00/)).toBeTruthy();
    expect(within(row).queryByRole('button', { name: 'Link the insurance deposit' })).toBeNull();
    expect(within(row).queryByText('Post this expense first.')).toBeNull();
  });

  it('edits a posted expense once, checks what was typed, and hands focus back', async () => {
    const calls = install('household', { ...expense, status: 'posted', postedEntryId: 'e1' });
    render(<ExpensesScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Edit Sample clinic' }));
    const form = screen.getByRole('group', { name: 'Edit Sample clinic' });
    expect(document.activeElement).toBe(within(form).getByLabelText('Paid to'));
    expect(within(form).getByText('Changing the amount or date reverses the old entry and posts one new one.')).toBeTruthy();
    const amount = within(form).getByLabelText('Amount ($)') as HTMLInputElement;
    expect(amount.value).toBe('300.00');
    fireEvent.change(amount, { target: { value: '12.345' } });
    const save = within(form).getByRole('button', { name: 'Save changes' });
    fireEvent.click(save);
    expect(within(form).getByRole('alert').textContent).toBe('Enter an amount, like 1500.00.');
    expect(amount.getAttribute('aria-invalid')).toBe('true');
    fireEvent.change(amount, { target: { value: '1,250.50' } });
    fireEvent.click(save);
    fireEvent.click(save);
    await screen.findByText('Saved. The old entry is reversed and one new entry is posted.');
    const puts = calls.filter((c) => c.url === '/api/expenses/x1/details');
    expect(puts.map((c) => [c.method, c.body])).toEqual([['PUT', { paidTo: 'Sample clinic', amount: 1250.5, date: '2026-03-02' }]]);
    await waitFor(() => expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Edit Sample clinic' })));
  });

  it('keeps the edit open and says why when the server refuses', async () => {
    install('household', expense, undefined, () => json({ error: 'March 2026 is locked.' }, 400));
    render(<ExpensesScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Edit Sample clinic' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));
    expect((await screen.findByRole('alert')).textContent).toBe('March 2026 is locked.');
    expect((screen.getByRole('button', { name: 'Save changes' }) as HTMLButtonElement).disabled).toBe(false);
  });

  it('asks before deleting, says what happens to a posted expense, and clears the row', async () => {
    const calls = install('household', { ...expense, status: 'posted', postedEntryId: 'e1' });
    render(<ExpensesScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Delete Sample clinic' }));
    expect(screen.getByText(/A reversing entry takes this expense back out, and both entries stay/)).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Keep expense' }));
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false);
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Delete Sample clinic' }));
    fireEvent.click(screen.getByRole('button', { name: 'Delete Sample clinic' }));
    fireEvent.click(screen.getByRole('button', { name: 'Delete expense' }));
    await screen.findByText(DELETED);
    expect(calls.filter((c) => c.method === 'DELETE').map((c) => c.url)).toEqual(['/api/expenses/x1']);
    expect(screen.queryByText('Sample clinic')).toBeNull();
    expect(document.activeElement?.textContent).toContain(DELETED);
  });
});
