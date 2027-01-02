import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

// eslint-disable-next-line no-restricted-imports
import { brokenRules } from '../../test-a11y';
import { CustomerMoneyScreen } from './CustomerMoneyScreen';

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
 * Synthetic books. Each object is the camelCase JSON that CustomerMoneyUseCases.cs serializes to.
 * Names are generic placeholders.
 */
const cash = { accountId: 'a-cash', code: '1000', name: 'Cash' };
const income = { accountId: 'a-4000', code: '4000', name: 'Gross Receipts or Sales' };
const commissions = { accountId: 'a-6300', code: '6300', name: 'Commissions and Fees' };
const otherDeductions = { accountId: 'a-6200', code: '6200', name: 'Other Deductions' };

const deposit = { entryId: 'ent-dep-1', date: '2026-12-02', amount: 500, memo: 'Customer C payment', bankAccount: cash, held: false };
const heldDeposit = { entryId: 'ent-held-1', date: '2026-12-05', amount: 300, memo: 'Deposit from Customer E', bankAccount: cash, held: true };

const overview = {
  bankAccounts: [cash],
  incomeAccounts: [income],
  expenseAccounts: [commissions, otherDeductions],
  bounceCandidates: [deposit],
  heldDeposits: [],
  openChargebacks: [],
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

const bouncePreview = {
  entry: {
    lines: [
      line('4000', 'Gross Receipts or Sales', 'Sale taken back out of income', 500, 0),
      line('6300', 'Commissions and Fees', 'Returned item fee', 15, 0),
      line('1000', 'Cash', 'Payment returned', 0, 515),
    ],
    debit: 515,
    credit: 515,
    balances: true,
  },
};

const refundPreview = {
  entry: {
    lines: [
      line('4900', 'Sales Returns and Allowances', 'Refund to Customer D', 120, 0),
      line('2260', 'Sales Tax Payable', 'Sales tax refunded', 9.6, 0),
      line('1000', 'Cash', 'Refund paid', 0, 129.6),
    ],
    debit: 129.6,
    credit: 129.6,
    balances: true,
  },
};

const PREVIEW_BOUNCE = '/api/guided/customer-money/bounced-payment/preview';
const SAVE_BOUNCE = '/api/guided/customer-money/bounced-payment';
const PREVIEW_REFUND = '/api/guided/customer-money/refund/preview';
const SAVE_REFUND = '/api/guided/customer-money/refund';

const PREVIEW_CHARGEBACK = '/api/guided/customer-money/chargeback/preview';
const SAVE_CHARGEBACK = '/api/guided/customer-money/chargeback';
const PREVIEW_WON = '/api/guided/customer-money/chargeback-won/preview';
const SAVE_WON = '/api/guided/customer-money/chargeback-won';
const PREVIEW_DEPOSIT = '/api/guided/customer-money/deposit/preview';
const SAVE_DEPOSIT = '/api/guided/customer-money/deposit';
const PREVIEW_EARNED = '/api/guided/customer-money/deposit-earned/preview';
const SAVE_EARNED = '/api/guided/customer-money/deposit-earned';

const openCharge = { entryId: 'ent-cb-1', date: '2026-12-09', memo: 'Card sale, Customer F', amount: 200 };
const heldRow = { entryId: 'ent-held-1', date: '2026-12-05', customer: 'Customer E', memo: 'Deposit from Customer E', amount: 300 };

const chargebackPreview = {
  entry: {
    lines: [
      line('4900', 'Sales Returns and Allowances', 'Card chargeback', 200, 0),
      line('6300', 'Commissions and Fees', 'Chargeback fee', 15, 0),
      line('1000', 'Cash', 'Processor took back the charge', 0, 215),
    ],
    debit: 215,
    credit: 215,
    balances: true,
  },
};

const wonPreview = {
  entry: {
    lines: [
      line('1000', 'Cash', 'Chargeback won, money returned', 200, 0),
      line('4900', 'Sales Returns and Allowances', 'Chargeback won, money returned', 0, 200),
    ],
    debit: 200,
    credit: 200,
    balances: true,
  },
};

const depositPreview = {
  entry: {
    lines: [
      line('1000', 'Cash', 'Deposit from Customer G', 750, 0),
      line('2500', 'Customer Deposits', 'Held until the work is done', 0, 750),
    ],
    debit: 750,
    credit: 750,
    balances: true,
  },
};

const earnedPreview = {
  entry: {
    lines: [
      line('2500', 'Customer Deposits', 'Customer E work done', 300, 0),
      line('4000', 'Gross Receipts or Sales', 'Customer E work done', 0, 300),
    ],
    debit: 300,
    credit: 300,
    balances: true,
  },
};

const previews: Record<string, object> = {
  [PREVIEW_BOUNCE]: bouncePreview,
  [PREVIEW_REFUND]: refundPreview,
  [PREVIEW_CHARGEBACK]: chargebackPreview,
  [PREVIEW_WON]: wonPreview,
  [PREVIEW_DEPOSIT]: depositPreview,
  [PREVIEW_EARNED]: earnedPreview,
};

const candidates = [{ entryId: 'ent-bank-1', date: '2026-12-10', accountName: 'Cash', amount: 515, memo: 'imported returned item' }];

/** Stubs fetch. Every call is recorded so a test can check what was and was not sent. */
function install(overrides: Record<string, object> = {}) {
  const calls: Call[] = [];
  const served: Record<string, object> = { '/api/guided/customer-money': overview, ...overrides };
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET';
    const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as Record<string, unknown>) : null;
    calls.push({ url, method, body });
    const path = url.split('?')[0];
    if (path === '/api/links/candidates') return json(candidates);
    if (method === 'GET' && path in served) return json(served[path]);
    if (refusal && refusal.path === path) return json({ error: refusal.message }, 400);
    if (method === 'POST' && path.endsWith('/preview') && path in previews) return json(previews[path]);
    if (method === 'POST') return json({ entryId: 'ent-new' });
    return json({ error: `unexpected ${method} ${url}` }, 404);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

const pick = (name: RegExp) => fireEvent.click(screen.getByRole('radio', { name }));
const postsTo = (calls: Call[], path: string) => calls.filter((c) => c.method === 'POST' && c.url === path);

describe('CustomerMoneyScreen: bounced payment', () => {
  it('previews a sale taken back out of income, then saves with the income account and the default fee account', async () => {
    const calls = install();
    render(<CustomerMoneyScreen />);
    pick(/^A customer payment bounced/);
    await screen.findByLabelText('Original deposit');

    fireEvent.change(screen.getByLabelText('Customer'), { target: { value: 'Customer C' } });
    fireEvent.change(screen.getByLabelText('Original deposit'), { target: { value: 'ent-dep-1' } });
    fireEvent.change(screen.getByLabelText('What did it pay for?'), { target: { value: 'sale' } });
    fireEvent.change(screen.getByLabelText('Income account'), { target: { value: 'a-4000' } });
    fireEvent.change(screen.getByLabelText('Date the bank returned it'), { target: { value: '2026-12-10' } });
    fireEvent.change(screen.getByLabelText('Bank fee charged ($)'), { target: { value: '15.00' } });
    expect((screen.getByLabelText('Fee account') as HTMLSelectElement).value).toBe('a-6300');
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(await brokenRules(document.querySelector<HTMLElement>('.customer-money') ?? document.body)).toEqual([]);
    expect(postsTo(calls, SAVE_BOUNCE)).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Saved. $500.00 is back on the books for Customer C.')).toBeTruthy();
    expect(postsTo(calls, SAVE_BOUNCE)[0]?.body).toEqual({
      date: '2026-12-10',
      customer: 'Customer C',
      amount: 500,
      bankFee: 15,
      salesAccountId: 'a-4000',
      feeAccountId: 'a-6300',
      bankAccountId: 'a-cash',
      originalEntryId: 'ent-dep-1',
      entry: { mode: 'new' },
    });
  });

  it('a held deposit hides What did it pay for and sends no income account', async () => {
    const calls = install({ '/api/guided/customer-money': { ...overview, bounceCandidates: [heldDeposit] } });
    render(<CustomerMoneyScreen />);
    pick(/^A customer payment bounced/);
    await screen.findByLabelText('Original deposit');

    fireEvent.change(screen.getByLabelText('Customer'), { target: { value: 'Customer E' } });
    fireEvent.change(screen.getByLabelText('Original deposit'), { target: { value: 'ent-held-1' } });
    fireEvent.change(screen.getByLabelText('Date the bank returned it'), { target: { value: '2026-12-11' } });
    expect(screen.queryByLabelText('What did it pay for?')).toBeNull();
    expect(screen.getByText(/It was still held in 2500 Customer Deposits/)).toBeTruthy();
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect(await screen.findByText('Balances')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Saved. $300.00 is back on the books for Customer E.')).toBeTruthy();
    expect(postsTo(calls, SAVE_BOUNCE)[0]?.body).toMatchObject({
      originalEntryId: 'ent-held-1',
      amount: 300,
      salesAccountId: null,
      bankFee: 0,
      feeAccountId: null,
    });
  });

  it('a refused preview shows the server sentence and keeps Save off', async () => {
    const message = 'The amount and bank account must match the deposit that bounced.';
    refusal = { path: PREVIEW_BOUNCE, message };
    install();
    render(<CustomerMoneyScreen />);
    pick(/^A customer payment bounced/);
    await screen.findByLabelText('Original deposit');

    fireEvent.change(screen.getByLabelText('Customer'), { target: { value: 'Customer C' } });
    fireEvent.change(screen.getByLabelText('Original deposit'), { target: { value: 'ent-dep-1' } });
    fireEvent.change(screen.getByLabelText('What did it pay for?'), { target: { value: 'invoice' } });
    fireEvent.change(screen.getByLabelText('Date the bank returned it'), { target: { value: '2026-12-10' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect((await screen.findByRole('alert')).textContent).toBe(message);
    expect(screen.getByRole('button', { name: 'Save' })).toHaveProperty('disabled', true);
  });

  it('says so when no deposit can bounce', async () => {
    install({ '/api/guided/customer-money': { ...overview, bounceCandidates: [] } });
    render(<CustomerMoneyScreen />);
    pick(/^A customer payment bounced/);

    expect(await screen.findByText(/No deposit on a bank or card account is waiting to bounce/)).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Save' })).toBeNull();
  });
});

describe('CustomerMoneyScreen: refund', () => {
  it('previews Dr returns and Dr tax, Cr bank, then saves and says how much income went down', async () => {
    const calls = install();
    render(<CustomerMoneyScreen />);
    pick(/^I refunded a customer/);
    await screen.findByLabelText('Bank account');

    fireEvent.change(screen.getByLabelText('Customer'), { target: { value: 'Customer D' } });
    fireEvent.change(screen.getByLabelText('Date paid back'), { target: { value: '2026-12-11' } });
    fireEvent.change(screen.getByLabelText('Refund amount ($)'), { target: { value: '129.60' } });
    fireEvent.change(screen.getByLabelText('Sales tax in the refund ($)'), { target: { value: '9.60' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a-cash' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(postsTo(calls, SAVE_REFUND)).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Saved. Income went down by $120.00.')).toBeTruthy();
    expect(postsTo(calls, SAVE_REFUND)[0]?.body).toEqual({
      date: '2026-12-11',
      customer: 'Customer D',
      amount: 129.6,
      salesTax: 9.6,
      bankAccountId: 'a-cash',
      entry: { mode: 'new' },
    });
  });

  it('sales tax above the refund is shown and no preview is asked for', async () => {
    const calls = install();
    render(<CustomerMoneyScreen />);
    pick(/^I refunded a customer/);
    await screen.findByLabelText('Bank account');

    fireEvent.change(screen.getByLabelText('Refund amount ($)'), { target: { value: '100.00' } });
    fireEvent.change(screen.getByLabelText('Sales tax in the refund ($)'), { target: { value: '200.00' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a-cash' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect(await screen.findByText("Sales tax can't be more than the refund.")).toBeTruthy();
    expect(calls.filter((c) => c.url === PREVIEW_REFUND)).toHaveLength(0);
  });

  it('a refused preview shows the server sentence', async () => {
    const message = 'Pick the bank or card account the money moved through.';
    refusal = { path: PREVIEW_REFUND, message };
    install();
    render(<CustomerMoneyScreen />);
    pick(/^I refunded a customer/);
    await screen.findByLabelText('Bank account');

    fireEvent.change(screen.getByLabelText('Customer'), { target: { value: 'Customer D' } });
    fireEvent.change(screen.getByLabelText('Date paid back'), { target: { value: '2026-12-11' } });
    fireEvent.change(screen.getByLabelText('Refund amount ($)'), { target: { value: '129.60' } });
    fireEvent.change(screen.getByLabelText('Bank account'), { target: { value: 'a-cash' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect((await screen.findByRole('alert')).textContent).toBe(message);
  });
});

describe('CustomerMoneyScreen: chargeback', () => {
  it('previews the disputed sale and the fee, then saves with the default fee account', async () => {
    const calls = install();
    render(<CustomerMoneyScreen />);
    pick(/^A customer disputed a card charge/);
    await screen.findByLabelText('Charge disputed ($)');

    fireEvent.change(screen.getByLabelText('Date the charge was disputed'), { target: { value: '2026-12-10' } });
    fireEvent.change(screen.getByLabelText('Charge disputed ($)'), { target: { value: '200.00' } });
    fireEvent.change(screen.getByLabelText('Dispute fee ($)'), { target: { value: '15.00' } });
    fireEvent.change(screen.getByLabelText('Bank or card account'), { target: { value: 'a-cash' } });
    expect((screen.getByLabelText('Fee account') as HTMLSelectElement).value).toBe('a-6300');
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(await brokenRules(document.querySelector<HTMLElement>('.customer-money') ?? document.body)).toEqual([]);
    expect(postsTo(calls, SAVE_CHARGEBACK)).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Saved. Income went down by $200.00. The bank is down by $215.00.')).toBeTruthy();
    expect(postsTo(calls, SAVE_CHARGEBACK)[0]?.body).toEqual({
      date: '2026-12-10',
      description: null,
      amount: 200,
      fee: 15,
      feeAccountId: 'a-6300',
      bankAccountId: 'a-cash',
      entry: { mode: 'new' },
    });
  });

  it('a won chargeback posts the money back once, for the open chargeback picked', async () => {
    const calls = install({ '/api/guided/customer-money': { ...overview, openChargebacks: [openCharge] } });
    render(<CustomerMoneyScreen />);
    pick(/^A customer disputed a card charge/);
    await screen.findByLabelText('Status');

    fireEvent.change(screen.getByLabelText('Status'), { target: { value: 'won' } });
    fireEvent.change(screen.getByLabelText('Disputed charge'), { target: { value: 'ent-cb-1' } });
    fireEvent.change(screen.getByLabelText('Date the money came back'), { target: { value: '2026-12-12' } });
    fireEvent.change(screen.getByLabelText('Bank or card account'), { target: { value: 'a-cash' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect(await screen.findByText('Balances')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Saved. $200.00 is back in the bank and in income, once.')).toBeTruthy();
    expect(postsTo(calls, SAVE_WON)[0]?.body).toEqual({
      date: '2026-12-12',
      chargebackEntryId: 'ent-cb-1',
      bankAccountId: 'a-cash',
      entry: { mode: 'new' },
    });
  });

  it('a refused chargeback preview shows the server sentence and keeps Save off', async () => {
    const message = 'Pick an active expense account for the chargeback fee.';
    refusal = { path: PREVIEW_CHARGEBACK, message };
    install();
    render(<CustomerMoneyScreen />);
    pick(/^A customer disputed a card charge/);
    await screen.findByLabelText('Charge disputed ($)');

    fireEvent.change(screen.getByLabelText('Date the charge was disputed'), { target: { value: '2026-12-10' } });
    fireEvent.change(screen.getByLabelText('Charge disputed ($)'), { target: { value: '200.00' } });
    fireEvent.change(screen.getByLabelText('Dispute fee ($)'), { target: { value: '15.00' } });
    fireEvent.change(screen.getByLabelText('Bank or card account'), { target: { value: 'a-cash' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect((await screen.findByRole('alert')).textContent).toBe(message);
    expect(screen.getByRole('button', { name: 'Save' })).toHaveProperty('disabled', true);
  });
});

describe('CustomerMoneyScreen: deposit', () => {
  it('a deposit taken in before the work is held in 2500, not income, and saves with the entry choice', async () => {
    const calls = install();
    render(<CustomerMoneyScreen />);
    pick(/^A customer paid before I did the work/);
    await screen.findByLabelText('Amount received ($)');

    fireEvent.change(screen.getByLabelText('Customer'), { target: { value: 'Customer G' } });
    fireEvent.change(screen.getByLabelText('Date received'), { target: { value: '2026-12-11' } });
    fireEvent.change(screen.getByLabelText('Amount received ($)'), { target: { value: '750.00' } });
    fireEvent.change(screen.getByLabelText('Bank or card account'), { target: { value: 'a-cash' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(postsTo(calls, SAVE_DEPOSIT)).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Saved. $750.00 is held in 2500 Customer Deposits until the work is done.')).toBeTruthy();
    expect(postsTo(calls, SAVE_DEPOSIT)[0]?.body).toEqual({
      date: '2026-12-11',
      customer: 'Customer G',
      amount: 750,
      bankAccountId: 'a-cash',
      entry: { mode: 'new' },
    });
  });

  it('mark as earned moves a held deposit to income once, with no bank account and no entry choice', async () => {
    const calls = install({ '/api/guided/customer-money': { ...overview, heldDeposits: [heldRow] } });
    render(<CustomerMoneyScreen />);
    pick(/^A customer paid before I did the work/);
    await screen.findByLabelText('What now?');

    fireEvent.change(screen.getByLabelText('What now?'), { target: { value: 'earned' } });
    fireEvent.change(screen.getByLabelText('Held deposit'), { target: { value: 'ent-held-1' } });
    fireEvent.change(screen.getByLabelText('Date the work was done'), { target: { value: '2026-12-15' } });
    fireEvent.change(screen.getByLabelText('Income account'), { target: { value: 'a-4000' } });
    expect(screen.queryByLabelText('Post new entry')).toBeNull();
    expect(await screen.findByText('Balances')).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Save' }));
    expect(await screen.findByText('Saved. $300.00 is income now.')).toBeTruthy();
    expect(postsTo(calls, SAVE_EARNED)[0]?.body).toEqual({
      date: '2026-12-15',
      depositEntryId: 'ent-held-1',
      salesAccountId: 'a-4000',
    });
  });
});
