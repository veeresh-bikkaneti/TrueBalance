import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

// eslint-disable-next-line no-restricted-imports
import { brokenRules } from '../../test-a11y';
import { LoanPaymentScreen } from './LoanPaymentScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

interface Call {
  url: string;
  method: string;
  body: Record<string, unknown> | null;
}

/** The server's sentence for a refused request on one path. Set per test. */
let refusal: { path: string; message: string } | null = null;

afterEach(() => {
  refusal = null;
  vi.unstubAllGlobals();
});

/*
 * Synthetic books. Each object is the camelCase JSON that LoanPayment.cs, CardPayment.cs and CardInterest.cs serialize to.
 * Names are generic placeholders.
 */
const cash = { accountId: 'a-cash', code: '1000', name: 'Cash' };
const card = { accountId: 'a-2300', code: '2300', name: 'Credit Card Payable' };

const loanOverview = {
  bankAccounts: [cash],
  loanAccounts: [{ accountId: 'a-2100', code: '2100', name: 'Notes Payable: equipment loan', balance: 24500 }],
  assetAccounts: [],
  nextLoanCode: '2101',
  interestAccountCode: '5700',
  interestAccountName: 'Interest',
  interestAccounts: [
    { code: '5700', name: 'Interest' },
    { code: '6350', name: 'Other Interest' },
  ],
};

const cardPaymentOverview = { bankAccounts: [cash], cardAccounts: [card] };
const cardInterestOverview = { cardAccounts: [card], interestAccountCode: '5700', interestAccountName: 'Interest' };

const overviews: Record<string, object> = {
  '/api/guided/loan-payments': loanOverview,
  '/api/guided/card-payments': cardPaymentOverview,
  '/api/guided/card-interest': cardInterestOverview,
};

const line = (code: string, name: string, memo: string, debit: number, credit: number) => ({
  accountId: `a-${code}`,
  code,
  name,
  willBeAdded: false,
  memo,
  debit,
  credit,
});

const loanPreview = {
  entry: {
    lines: [
      line('5700', 'Interest', 'Equipment loan interest', 212.4, 0),
      line('2100', 'Notes Payable', 'Equipment loan principal', 1037.6, 0),
      line('1000', 'Cash', 'Loan payment', 0, 1250),
    ],
    debit: 1250,
    credit: 1250,
    balances: true,
  },
  principal: 1037.6,
  interest: 212.4,
  borrowing: null,
};

const cardPaymentPreview = {
  entry: {
    lines: [line('2300', 'Credit Card Payable', 'Card payment', 800, 0), line('1000', 'Cash', 'Card payment', 0, 800)],
    debit: 800,
    credit: 800,
    balances: true,
  },
};

const cardInterestPreview = {
  entry: {
    lines: [line('5700', 'Interest', 'Card interest', 45.1, 0), line('2300', 'Credit Card Payable', 'Card interest', 0, 45.1)],
    debit: 45.1,
    credit: 45.1,
    balances: true,
  },
};

const previews: Record<string, object> = {
  '/api/guided/loan-payments/preview': loanPreview,
  '/api/guided/card-payments/preview': cardPaymentPreview,
  '/api/guided/card-interest/preview': cardInterestPreview,
};

const candidates = [{ entryId: 'ent-bank-1', date: '2026-12-05', accountName: 'Cash', amount: 1250, memo: 'imported loan payment' }];

/** Stubs fetch. Every call is recorded so a test can check what was and was not sent. */
function install(overrides: Record<string, object> = {}) {
  const calls: Call[] = [];
  const served = { ...overviews, ...overrides };
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET';
    const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as Record<string, unknown>) : null;
    calls.push({ url, method, body });
    const path = url.split('?')[0];
    if (path === '/api/links/candidates') return json(candidates);
    if (method === 'GET' && path in served) return json(served[path]);
    if (refusal && refusal.path === path) return json({ error: refusal.message }, 400);
    if (method === 'POST' && path.endsWith('/preview') && path in previews) return json({ ...previews, ...overrides }[path]);
    if (method === 'POST') return json({ entryId: 'ent-new' });
    return json({ error: `unexpected ${method} ${url}` }, 404);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

const pick = (name: RegExp) => fireEvent.click(screen.getByRole('radio', { name }));

/** Fills a loan payment the way a person would: 1250.00 paid, 212.40 of it interest. */
function fillLoan() {
  fireEvent.change(screen.getByLabelText('Loan'), { target: { value: 'a-2100' } });
  fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2026-12-05' } });
  fireEvent.change(screen.getByLabelText('Payment ($)'), { target: { value: '1250.00' } });
  fireEvent.change(screen.getByLabelText("Interest, from the lender's statement ($)"), { target: { value: '212.40' } });
  fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a-cash' } });
}

const postsTo = (calls: Call[], path: string) => calls.filter((c) => c.method === 'POST' && c.url === path);

describe('LoanPaymentScreen', () => {
  it('empty: shows the prompt and sends nothing until a kind is picked', () => {
    const calls = install();
    render(<LoanPaymentScreen />);

    expect(screen.getByText('Pick what you are recording to see the form.')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Save split' })).toBeNull();
    expect(calls).toHaveLength(0);
  });

  it('empty: a loan with no loan accounts still offers a new loan', async () => {
    install({ '/api/guided/loan-payments': { ...loanOverview, loanAccounts: [] } });
    render(<LoanPaymentScreen />);

    pick(/^Loan payment/);
    expect(await screen.findByText('No loan accounts yet. Name a new loan to record this payment.')).toBeTruthy();
    expect(screen.getByRole('option', { name: 'New loan' })).toBeTruthy();
  });

  it('error: interest above the payment shows the sentence, keeps Save off, and never asks for a preview', async () => {
    const calls = install();
    render(<LoanPaymentScreen />);
    pick(/^Loan payment/);
    await screen.findByLabelText('Payment ($)');

    fillLoan();
    fireEvent.change(screen.getByLabelText("Interest, from the lender's statement ($)"), { target: { value: '1300.00' } });

    expect(await screen.findByText("Interest can't be more than the $1,250.00 payment.")).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Save split' })).toHaveProperty('disabled', true);
    expect(calls.filter((c) => c.url.endsWith('/preview'))).toHaveLength(0);
  });

  it('error: a refused preview shows the server sentence', async () => {
    refusal = {
      path: '/api/guided/loan-payments/preview',
      message: 'The interest must be less than the payment, so some of it goes to the loan.',
    };
    install();
    render(<LoanPaymentScreen />);
    pick(/^Loan payment/);
    await screen.findByLabelText('Payment ($)');

    fillLoan();
    fireEvent.change(screen.getByLabelText("Interest, from the lender's statement ($)"), { target: { value: '1250.00' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect((await screen.findByRole('alert')).textContent).toBe(refusal.message);
  });

  it('preview before Save, new entry, then saved with the split and the balance after it', async () => {
    const calls = install();
    render(<LoanPaymentScreen />);
    pick(/^Loan payment/);
    await screen.findByLabelText('Payment ($)');

    fillLoan();
    fireEvent.click(screen.getByLabelText('Post new entry'));
    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(await brokenRules(document.querySelector<HTMLElement>('.loan-payment') ?? document.body)).toEqual([]);
    expect(postsTo(calls, '/api/guided/loan-payments')).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save split' }));
    expect(await screen.findByText('Split saved. Loan balance: $23,462.40.')).toBeTruthy();
    expect(postsTo(calls, '/api/guided/loan-payments')[0]?.body).toEqual({
      date: '2026-12-05',
      paymentAmount: 1250,
      interestAmount: 212.4,
      loanAccountId: 'a-2100',
      newLoanName: null,
      bankAccountId: 'a-cash',
      interestAccountCode: '5700',
      entry: { mode: 'new' },
      startingBalance: null,
      borrowing: null,
      borrowEntry: null,
      borrowAssetId: null,
      borrowedOn: null,
      borrowedAmount: null,
    });
  });

  it('bank line entry: picks the imported line and saves with its entry id', async () => {
    const calls = install();
    render(<LoanPaymentScreen />);
    pick(/^Loan payment/);
    await screen.findByLabelText('Payment ($)');

    fillLoan();
    fireEvent.click(screen.getByLabelText('Use the bank line already imported'));
    fireEvent.change(await screen.findByLabelText('Bank line already in books (same amount, within 3 days)'), {
      target: { value: 'ent-bank-1' },
    });
    expect(await screen.findByText('Balances')).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Save split' }));
    expect(await screen.findByText('Split saved. Loan balance: $23,462.40.')).toBeTruthy();
    expect(postsTo(calls, '/api/guided/loan-payments')[0]?.body?.entry).toEqual({ mode: 'existing', entryId: 'ent-bank-1' });
  });

  it('card payment: the whole amount with no interest field, previewed as Dr card Cr bank, then saved', async () => {
    const calls = install();
    render(<LoanPaymentScreen />);
    pick(/^Card payment/);
    await screen.findByLabelText('Amount ($)');

    expect(screen.queryByLabelText(/Interest/)).toBeNull();
    fireEvent.change(screen.getByLabelText('Card'), { target: { value: 'a-2300' } });
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2026-12-20' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '800.00' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a-cash' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));
    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(postsTo(calls, '/api/guided/card-payments')).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    expect(await screen.findByText('Payment saved. 2300 Credit Card Payable paid $800.00.')).toBeTruthy();
    expect(postsTo(calls, '/api/guided/card-payments')[0]?.body).toEqual({
      date: '2026-12-20',
      amount: 800,
      cardAccountId: 'a-2300',
      bankAccountId: 'a-cash',
      entry: { mode: 'new' },
    });
  });

  it('card payment: with no card accounts, says so and shows no form', async () => {
    install({ '/api/guided/card-payments': { bankAccounts: [cash], cardAccounts: [] } });
    render(<LoanPaymentScreen />);
    pick(/^Card payment/);

    expect(await screen.findByText('No credit card accounts yet. Add one under Accounts first.')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Save payment' })).toBeNull();
  });

  it('card interest charge: previewed as Dr interest Cr card, then saved with the statement date', async () => {
    const calls = install();
    render(<LoanPaymentScreen />);
    pick(/^Card interest charge/);
    await screen.findByLabelText('Statement date');

    fireEvent.change(screen.getByLabelText('Statement date'), { target: { value: '2026-12-31' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '45.10' } });
    fireEvent.change(screen.getByLabelText('Card'), { target: { value: 'a-2300' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));
    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(postsTo(calls, '/api/guided/card-interest')).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save interest' }));
    expect(await screen.findByText('Interest saved. $45.10 went to interest on 2300 Credit Card Payable.')).toBeTruthy();
    expect(postsTo(calls, '/api/guided/card-interest')[0]?.body).toEqual({
      statementDate: '2026-12-31',
      amount: 45.1,
      cardAccountId: 'a-2300',
      entry: { mode: 'new' },
    });
  });

  it('card interest charge: a refused save keeps the form and shows the server sentence', async () => {
    refusal = { path: '/api/guided/card-interest', message: 'Pick the card the charge is on.' };
    install();
    render(<LoanPaymentScreen />);
    pick(/^Card interest charge/);
    await screen.findByLabelText('Statement date');

    fireEvent.change(screen.getByLabelText('Statement date'), { target: { value: '2026-12-31' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '45.10' } });
    fireEvent.change(screen.getByLabelText('Card'), { target: { value: 'a-2300' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));
    await screen.findByText('Balances');
    fireEvent.click(screen.getByRole('button', { name: 'Save interest' }));

    expect((await screen.findByRole('alert')).textContent).toBe('Pick the card the charge is on.');
    expect(screen.getByRole('button', { name: 'Save interest' })).toBeTruthy();
  });

  it('new loan owed before the books started: shows both entries and sends the balance and choice', async () => {
    const calls = install({
      '/api/guided/loan-payments/preview': { ...loanPreview, borrowing: loanPreview.entry },
    });
    render(<LoanPaymentScreen />);
    pick(/^Loan payment/);
    await screen.findByLabelText('Payment ($)');

    fillLoan();
    const option = screen.getByRole('option', { name: 'New loan' }) as HTMLOptionElement;
    fireEvent.change(screen.getByLabelText('Loan'), { target: { value: option.value } });
    fireEvent.change(screen.getByLabelText('New loan name'), { target: { value: 'Equipment loan' } });
    fireEvent.change(screen.getByLabelText(/^Balance before this payment/), { target: { value: '24500.00' } });
    fireEvent.click(screen.getByLabelText('Before these books started'));
    fireEvent.click(screen.getByLabelText('Post new entry'));
    expect(await screen.findAllByText('Balances')).toHaveLength(2);
    expect(postsTo(calls, '/api/guided/loan-payments')).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save split' }));
    await vi.waitFor(() => expect(postsTo(calls, '/api/guided/loan-payments')).toHaveLength(1));
    expect(postsTo(calls, '/api/guided/loan-payments')[0]?.body).toMatchObject({
      loanAccountId: null,
      newLoanName: 'Equipment loan',
      startingBalance: 24500,
      borrowing: 'before',
      borrowedOn: null,
    });
  });

  it('new loan into the bank: looks for the deposit around the date borrowed and sends that date', async () => {
    const calls = install({
      '/api/guided/loan-payments/preview': { ...loanPreview, borrowing: loanPreview.entry },
    });
    render(<LoanPaymentScreen />);
    pick(/^Loan payment/);
    await screen.findByLabelText('Payment ($)');

    fillLoan();
    const option = screen.getByRole('option', { name: 'New loan' }) as HTMLOptionElement;
    fireEvent.change(screen.getByLabelText('Loan'), { target: { value: option.value } });
    fireEvent.change(screen.getByLabelText('New loan name'), { target: { value: 'Equipment loan' } });
    fireEvent.change(screen.getByLabelText(/^Balance before this payment/), { target: { value: '24500.00' } });
    expect(screen.queryByLabelText('Date borrowed')).toBeNull();
    fireEvent.click(screen.getByLabelText('This year, and the money came into a bank account'));
    fireEvent.change(screen.getByLabelText('Date borrowed'), { target: { value: '2026-11-10' } });
    const [depositChoice, paymentChoice] = screen.getAllByLabelText('Use the bank line already imported');
    fireEvent.click(depositChoice!);
    await vi.waitFor(() =>
      expect(calls.some((c) => c.url.startsWith('/api/links/candidates') && c.url.includes('2026-11-10'))).toBe(true),
    );
    fireEvent.click(screen.getAllByLabelText('Post new entry')[0]!);
    fireEvent.click(screen.getAllByLabelText('Post new entry')[1]!);
    expect(paymentChoice).toBeTruthy();
    expect(await screen.findAllByText('Balances')).toHaveLength(2);
    fireEvent.click(screen.getByRole('button', { name: 'Save split' }));
    await vi.waitFor(() => expect(postsTo(calls, '/api/guided/loan-payments')).toHaveLength(1));
    expect(postsTo(calls, '/api/guided/loan-payments')[0]?.body).toMatchObject({
      borrowing: 'bank',
      borrowedOn: '2026-11-10',
    });
  });

  it('new loan into the bank: the deposit search and the borrowing use the amount borrowed, not the balance before', async () => {
    const calls = install({
      '/api/guided/loan-payments/preview': { ...loanPreview, borrowing: loanPreview.entry },
    });
    render(<LoanPaymentScreen />);
    pick(/^Loan payment/);
    await screen.findByLabelText('Payment ($)');

    fillLoan();
    const option = screen.getByRole('option', { name: 'New loan' }) as HTMLOptionElement;
    fireEvent.change(screen.getByLabelText('Loan'), { target: { value: option.value } });
    fireEvent.change(screen.getByLabelText('New loan name'), { target: { value: 'Equipment loan' } });
    fireEvent.change(screen.getByLabelText(/^Balance before this payment/), { target: { value: '800.00' } });
    fireEvent.click(screen.getByLabelText('This year, and the money came into a bank account'));
    fireEvent.change(screen.getByLabelText('Date borrowed'), { target: { value: '2026-11-10' } });
    fireEvent.change(screen.getByLabelText('Amount borrowed ($), if it differs from the balance'), { target: { value: '1000.00' } });
    fireEvent.click(screen.getAllByLabelText('Use the bank line already imported')[0]!);
    await vi.waitFor(() =>
      expect(
        calls.some((c) => c.url.startsWith('/api/links/candidates') && c.url.includes('amount=1000') && c.url.includes('2026-11-10')),
      ).toBe(true),
    );
    expect(calls.some((c) => c.url.startsWith('/api/links/candidates') && c.url.includes('amount=800'))).toBe(false);

    fireEvent.click(screen.getAllByLabelText('Post new entry')[0]!);
    fireEvent.click(screen.getAllByLabelText('Post new entry')[1]!);
    await vi.waitFor(() =>
      expect(calls.some((c) => c.url.endsWith('/preview') && c.body?.borrowedAmount === 1000)).toBe(true),
    );
  });

  const BANK_LINE_REFUSAL =
    "That asset's purchase was paid from an imported bank line, so it can't be linked here. Pick \"This year, and the money came into a bank account\" instead. Nothing was posted.";
  const assetOverrides = {
    '/api/guided/loan-payments': { ...loanOverview, assetAccounts: [{ accountId: 'a-1500', code: '1500', name: 'Equipment' }] },
    '/api/guided/loan-payments/booked-assets': [{ entryId: 'ent-asset-1', date: '2026-11-10', name: 'Sample equipment A', amount: 1000 }],
    '/api/guided/loan-payments/preview': { ...loanPreview, borrowing: loanPreview.entry },
  };

  /** A new loan, borrowed 2026-11-10 for 1000 that paid for the asset. */
  function pickAssetLoan() {
    fillLoan();
    const option = screen.getByRole('option', { name: 'New loan' }) as HTMLOptionElement;
    fireEvent.change(screen.getByLabelText('Loan'), { target: { value: option.value } });
    fireEvent.change(screen.getByLabelText('New loan name'), { target: { value: 'Equipment loan' } });
    fireEvent.change(screen.getByLabelText(/^Balance before this payment/), { target: { value: '1000.00' } });
    fireEvent.click(screen.getByLabelText('This year, and it paid for something (like equipment)'));
    fireEvent.change(screen.getByLabelText('Date borrowed'), { target: { value: '2026-11-10' } });
    fireEvent.change(screen.getByLabelText('Asset it paid for'), { target: { value: 'a-1500' } });
  }

  it('asset: the booked entry is shown as linked by default, and saving sends its entry id', async () => {
    const calls = install(assetOverrides);
    render(<LoanPaymentScreen />);
    pick(/^Loan payment/);
    await screen.findByLabelText('Payment ($)');

    pickAssetLoan();
    expect(await screen.findByText('Already booked: 2026-11-10, Sample equipment A, $1,000.00.')).toBeTruthy();
    expect(screen.getByRole('radio', { name: 'Link it (nothing new is added)' })).toHaveProperty('checked', true);
    expect(screen.getByRole('radio', { name: 'Book a new one (it is a different purchase)' })).toHaveProperty('checked', false);

    fireEvent.click(screen.getByLabelText('Post new entry'));
    expect(await screen.findAllByText('Balances')).toHaveLength(2);
    fireEvent.click(screen.getByRole('button', { name: 'Save split' }));
    await vi.waitFor(() => expect(postsTo(calls, '/api/guided/loan-payments')).toHaveLength(1));
    expect(postsTo(calls, '/api/guided/loan-payments')[0]?.body).toMatchObject({
      borrowing: 'asset',
      borrowAssetId: 'a-1500',
      borrowedOn: '2026-11-10',
      borrowEntry: { mode: 'existing', entryId: 'ent-asset-1' },
    });
  });

  it('asset: a match paid from a bank line is still shown, and the refusal appears on screen', async () => {
    refusal = { path: '/api/guided/loan-payments/preview', message: BANK_LINE_REFUSAL };
    install(assetOverrides);
    render(<LoanPaymentScreen />);
    pick(/^Loan payment/);
    await screen.findByLabelText('Payment ($)');

    pickAssetLoan();
    expect(await screen.findByText('Already booked: 2026-11-10, Sample equipment A, $1,000.00.')).toBeTruthy();
    fireEvent.click(screen.getByLabelText('Post new entry'));
    expect((await screen.findByRole('alert')).textContent).toBe(BANK_LINE_REFUSAL);
  });
});
