import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

// eslint-disable-next-line no-restricted-imports
import { brokenRules } from '../../test-a11y';
import { SalesTaxScreen } from './SalesTaxScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

interface Call {
  url: string;
  method: string;
  body: Record<string, unknown> | null;
}

/** The server's sentence for a refused save. Set per test. */
let refuseSave = '';

afterEach(() => {
  refuseSave = '';
  vi.unstubAllGlobals();
});

/** Synthetic books: the overview and preview are the real camelCase shapes of SalesTaxPaymentUseCases.cs and GuidedMoneyEndpoints.cs. */
const overview = {
  owed: 1236.4,
  lastPaid: '2026-10-20',
  bankAccounts: [{ accountId: 'a-bank', code: '1000', name: 'Operating Checking' }],
  expenseAccounts: [{ accountId: 'a-5600', code: '5600', name: 'Taxes and Licenses' }],
};

const previewed = {
  entry: {
    lines: [
      { accountId: 'a-tax', code: '2260', name: 'Sales Tax Payable', willBeAdded: false, memo: 'Oct to Dec 2026 return', debit: 1236.4, credit: 0 },
      { accountId: 'a-bank', code: '1000', name: 'Operating Checking', willBeAdded: false, memo: 'Oct to Dec 2026 return', debit: 0, credit: 1236.4 },
    ],
    debit: 1236.4,
    credit: 1236.4,
    balances: true,
  },
  owed: 1236.4,
  limit: 1236.4,
};

/** Stubs fetch. A saved payment clears the owed amount, so the reload after Save shows the new state. */
function install(served: object = overview) {
  const calls: Call[] = [];
  let current = served;
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const call: Call = {
      url,
      method: init?.method ?? 'GET',
      body: typeof init?.body === 'string' ? (JSON.parse(init.body) as Record<string, unknown>) : null,
    };
    calls.push(call);
    if (url === '/api/guided/sales-tax' && call.method === 'GET') return json(current);
    if (url === '/api/guided/sales-tax/preview' && call.method === 'POST') return json(previewed);
    if (url === '/api/guided/sales-tax' && call.method === 'POST') {
      if (refuseSave) return json({ error: refuseSave }, 400);
      current = { ...overview, owed: 0, lastPaid: '2027-01-20' };
      return json({ entryId: 'ent-new' });
    }
    return json({ error: `unexpected ${call.method} ${url}` }, 404);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

/** Fills the form the way a person would. The tax part is 1236.40; the late fee stays empty. */
function fillPayment() {
  fireEvent.change(screen.getByLabelText('Paid to'), { target: { value: 'Example State' } });
  fireEvent.change(screen.getByLabelText('Period it covers'), { target: { value: 'Oct to Dec 2026' } });
  fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2027-01-20' } });
  fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '1236.40' } });
  fireEvent.change(screen.getByLabelText('Paid from'), { target: { value: 'a-bank' } });
  fireEvent.click(screen.getByLabelText('Post new entry'));
}

describe('SalesTaxScreen', () => {
  it('shows the owed amount and the last payment, and passes the accessibility check', async () => {
    install();
    render(<SalesTaxScreen />);

    expect(await screen.findByText('$1,236.40')).toBeTruthy();
    expect(screen.getByText('Oct 20 2026')).toBeTruthy();
    expect(await brokenRules(document.querySelector<HTMLElement>('.sales-tax') ?? document.body)).toEqual([]);
  });

  it('asks for the date only after the date field is left empty, and links the message to the input', async () => {
    install();
    render(<SalesTaxScreen />);
    await screen.findByText('$1,236.40');

    const date = screen.getByLabelText('Date paid');
    expect(screen.queryByText('Choose the date you paid.')).toBeNull();
    expect(date.getAttribute('aria-invalid')).toBeNull();

    fireEvent.blur(date);
    const message = await screen.findByText('Choose the date you paid.');
    expect(message.id).not.toBe('');
    expect(date.getAttribute('aria-invalid')).toBe('true');
    expect(date.getAttribute('aria-describedby')).toBe(message.id);
  });

  it('drops the date message once a date is entered, and brings it back if the date is cleared', async () => {
    install();
    render(<SalesTaxScreen />);
    await screen.findByText('$1,236.40');

    const date = screen.getByLabelText('Date paid');
    fireEvent.blur(date);
    await screen.findByText('Choose the date you paid.');

    fireEvent.change(date, { target: { value: '2027-01-20' } });
    await waitFor(() => expect(screen.queryByText('Choose the date you paid.')).toBeNull());
    expect(date.getAttribute('aria-invalid')).toBeNull();
    expect(date.getAttribute('aria-describedby')).toBeNull();

    fireEvent.change(date, { target: { value: '' } });
    expect(await screen.findByText('Choose the date you paid.')).toBeTruthy();
  });

  it('shows the Dr/Cr preview, posts nothing until Save, then posts the right body', async () => {
    const calls = install();
    render(<SalesTaxScreen />);
    await screen.findByText('$1,236.40');

    fillPayment();
    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(calls.filter((c) => c.method === 'POST' && c.url === '/api/guided/sales-tax')).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));

    expect(await screen.findByText('Payment saved. Sales tax owed: $0.00.')).toBeTruthy();
    const save = calls.find((c) => c.method === 'POST' && c.url === '/api/guided/sales-tax');
    expect(save?.body).toEqual({
      datePaid: '2027-01-20',
      period: 'Oct to Dec 2026',
      paidTo: 'Example State',
      amount: 1236.4,
      lateFee: 0,
      feeAccountId: null,
      paidFromAccountId: 'a-bank',
      entry: { mode: 'new' },
    });
  });

  it('shows the server refusal sentence and keeps the form', async () => {
    refuseSave = 'Pick the bank or card account it was paid from.';
    install();
    render(<SalesTaxScreen />);
    await screen.findByText('$1,236.40');

    fillPayment();
    await screen.findByText('Balances');
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));

    expect((await screen.findByRole('alert')).textContent).toBe('Pick the bank or card account it was paid from.');
    expect(screen.getByRole('button', { name: 'Save payment' })).toBeTruthy();
  });

  it('refuses an amount over what is owed and keeps Save off', async () => {
    const calls = install();
    render(<SalesTaxScreen />);
    await screen.findByText('$1,236.40');

    fillPayment();
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '1500.00' } });

    expect(
      await screen.findByText('This is more than the $1,236.40 you owe. Enter the tax part only, and put any late fee below.'),
    ).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Save payment' })).toHaveProperty('disabled', true);
    // Filling the form first asked for a preview at 1236.40. Nothing may ask for the refused 1500.
    expect(calls.filter((c) => c.url === '/api/guided/sales-tax/preview').some((c) => c.body?.amount === 1500)).toBe(false);
  });

  it('shows the empty state with no form when nothing is owed', async () => {
    install({ ...overview, owed: 0, lastPaid: null });
    render(<SalesTaxScreen />);

    expect(await screen.findByText('No sales tax collected yet. Sales tax shows here once a sale records it.')).toBeTruthy();
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Save payment' })).toBeNull());
  });
});
