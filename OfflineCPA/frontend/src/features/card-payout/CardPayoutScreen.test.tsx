import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

// eslint-disable-next-line no-restricted-imports
import { brokenRules } from '../../test-a11y';
import { CardPayoutScreen } from './CardPayoutScreen';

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

/**
 * Synthetic books. Each object is the camelCase JSON that CardPayout.cs records serialize to:
 * CardPayoutOverview, CardPayoutRow and FlowAccount, and CardPayoutPreview with EntryPreview (lines, debit, credit, balances).
 * Dates are DateOnly, so they arrive as yyyy-MM-dd.
 */
const overview = {
  payouts: [
    {
      rowId: 'row-1',
      date: '2026-12-18',
      bankAccountId: 'a-cash',
      bankCode: '1000',
      description: 'Card processor payout',
      amount: 1842.15,
      status: 'pending',
      entryId: null,
    },
  ],
  bankAccounts: [{ accountId: 'a-cash', code: '1000', name: 'Cash' }],
  salesAccounts: [{ accountId: 'a-4000', code: '4000', name: 'Gross Receipts or Sales' }],
  feeAccountCode: '6200',
  feeAccountName: 'Other Deductions',
};

const previewed = {
  entry: {
    lines: [
      { accountId: 'a-cash', code: '1000', name: 'Cash', willBeAdded: false, memo: 'Card processor payout', debit: 1842.15, credit: 0 },
      { accountId: 'a-6200', code: '6200', name: 'Other Deductions', willBeAdded: false, memo: 'Processor fee', debit: 65.85, credit: 0 },
      { accountId: 'a-4000', code: '4000', name: 'Gross Receipts or Sales', willBeAdded: false, memo: 'Card sales before fees', debit: 0, credit: 1800 },
      { accountId: 'a-2260', code: '2260', name: 'Sales Tax Payable', willBeAdded: true, memo: 'Sales tax collected', debit: 0, credit: 108 },
    ],
    debit: 1908,
    credit: 1908,
    balances: true,
  },
  parts: 1842.15,
};

/** Stubs fetch. A saved split leaves the payout list, so the reload after Save shows no payouts. */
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
    if (url === '/api/guided/card-payouts' && call.method === 'GET') return json(current);
    if (url === '/api/guided/card-payouts/preview' && call.method === 'POST') return json(previewed);
    if (url === '/api/guided/card-payouts' && call.method === 'POST') {
      if (refuseSave) return json({ error: refuseSave }, 400);
      current = { ...overview, payouts: [] };
      return json({ entryId: 'ent-split' });
    }
    return json({ error: `unexpected ${call.method} ${url}` }, 404);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

/** Fills the split the way a person would: 1800.00 sales, 108.00 tax, 65.85 fee, the 1842.15 bank line. */
function fillSplit(fee = '65.85') {
  fireEvent.change(screen.getByLabelText('Card sales before fees ($)'), { target: { value: '1800.00' } });
  fireEvent.change(screen.getByLabelText('Sales tax collected ($)'), { target: { value: '108.00' } });
  fireEvent.change(screen.getByLabelText('Processor fee ($)'), { target: { value: fee } });
  fireEvent.click(screen.getByLabelText('Use the bank line already imported'));
  fireEvent.change(screen.getByLabelText('Bank line already in books (same amount, within 3 days)'), { target: { value: 'row-1' } });
}

describe('CardPayoutScreen', () => {
  it('shows the empty state with no form when there are no card payouts', async () => {
    install({ ...overview, payouts: [] });
    render(<CardPayoutScreen />);

    expect(await screen.findByText('No card payouts in the bank lines yet. Import a bank statement to split a payout.')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'Save split' })).toBeNull();
  });

  it('shows the three stats, the fee account from the chart, and passes the accessibility check', async () => {
    install();
    render(<CardPayoutScreen />);

    expect(await screen.findByLabelText('Processor fee ($)')).toBeTruthy();
    expect(screen.getByText('Sales + tax - fee')).toBeTruthy();
    expect(screen.getByText('Difference')).toBeTruthy();
    expect(screen.getByDisplayValue('6200 Other Deductions')).toBeTruthy();
    expect(await brokenRules(document.querySelector<HTMLElement>('.card-payout') ?? document.body)).toEqual([]);
  });

  it('shows the Dr/Cr preview only once the split balances, posts nothing until Save, then posts the right body', async () => {
    const calls = install();
    render(<CardPayoutScreen />);
    await screen.findByLabelText('Processor fee ($)');

    fillSplit();
    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(calls.filter((c) => c.method === 'POST' && c.url === '/api/guided/card-payouts')).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save split' }));

    expect(await screen.findByText('Split saved. Card sales $1,800.00, fee $65.85, sales tax $108.00.')).toBeTruthy();
    const save = calls.find((c) => c.method === 'POST' && c.url === '/api/guided/card-payouts');
    expect(save?.body).toEqual({
      date: '2026-12-18',
      bankAmount: 1842.15,
      grossSales: 1800,
      processorFee: 65.85,
      salesTax: 108,
      salesAccountId: 'a-4000',
      bankAccountId: 'a-cash',
      entry: { mode: 'existing', entryId: 'row-1' },
    });
  });

  it('shows the mismatch sentence on the processor fee field and keeps Save off', async () => {
    const calls = install();
    render(<CardPayoutScreen />);
    await screen.findByLabelText('Processor fee ($)');

    // The line is picked first, then the fee is edited, so the chosen line is still listed when the mismatch shows.
    fillSplit();
    await screen.findByText('Balances');
    const previewsBefore = calls.filter((c) => c.url === '/api/guided/card-payouts/preview').length;
    fireEvent.change(screen.getByLabelText('Processor fee ($)'), { target: { value: '63.70' } });

    const fee = screen.getByLabelText('Processor fee ($)');
    const message = await screen.findByText(
      'The parts add up to $1,844.30, but the bank line is $1,842.15. They are $2.15 apart.',
    );
    expect(fee.getAttribute('aria-invalid')).toBe('true');
    expect(fee.getAttribute('aria-describedby')).toBe(message.id);
    expect(screen.getByRole('button', { name: 'Save split' })).toHaveProperty('disabled', true);
    // A split that does not balance is never sent for a preview.
    expect(calls.filter((c) => c.url === '/api/guided/card-payouts/preview')).toHaveLength(previewsBefore);
  });

  it('shows the server refusal sentence and keeps the form', async () => {
    refuseSave = 'Pick the bank or card account the payout landed in.';
    install();
    render(<CardPayoutScreen />);
    await screen.findByLabelText('Processor fee ($)');

    fillSplit();
    await screen.findByText('Balances');
    fireEvent.click(screen.getByRole('button', { name: 'Save split' }));

    expect((await screen.findByRole('alert')).textContent).toBe('Pick the bank or card account the payout landed in.');
    expect(screen.getByRole('button', { name: 'Save split' })).toBeTruthy();
  });

  it('leaves the saved bank line out of the list after a save', async () => {
    install();
    render(<CardPayoutScreen />);
    await screen.findByLabelText('Processor fee ($)');

    fillSplit();
    await screen.findByText('Balances');
    fireEvent.click(screen.getByRole('button', { name: 'Save split' }));

    await screen.findByText('Split saved. Card sales $1,800.00, fee $65.85, sales tax $108.00.');
    // The reload after Save returns no payouts, so the split form is gone and the row cannot be picked again.
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Save split' })).toBeNull());
    expect(screen.queryByText('Card processor payout', { exact: false })).toBeNull();
  });

  it('lists only bank lines with the split amount, as the server matches them (same amount, within 3 days)', async () => {
    // The real overview shape: a second pending payout for 999.00 must not be offered for an 1842.15 split.
    install({
      ...overview,
      payouts: [...overview.payouts, { ...overview.payouts[0], rowId: 'row-2', description: 'Card processor payout, other batch', amount: 999 }],
    });
    render(<CardPayoutScreen />);
    await screen.findByLabelText('Processor fee ($)');

    fireEvent.change(screen.getByLabelText('Card sales before fees ($)'), { target: { value: '1800.00' } });
    fireEvent.change(screen.getByLabelText('Sales tax collected ($)'), { target: { value: '108.00' } });
    fireEvent.change(screen.getByLabelText('Processor fee ($)'), { target: { value: '65.85' } });
    fireEvent.click(screen.getByLabelText('Use the bank line already imported'));

    const picker = screen.getByLabelText('Bank line already in books (same amount, within 3 days)') as HTMLSelectElement;
    const shown = Array.from(picker.options).map((option) => option.textContent ?? '');
    expect(shown.some((text) => text.includes('$1,842.15'))).toBe(true);
    expect(shown.some((text) => text.includes('$999.00'))).toBe(false);
  });
});
