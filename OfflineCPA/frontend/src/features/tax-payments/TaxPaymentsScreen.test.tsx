import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

// eslint-disable-next-line no-restricted-imports
import { brokenRules } from '../../test-a11y';
import { appDate } from '../../shared/dates';
import { TaxPaymentsScreen } from './TaxPaymentsScreen';

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

let refusal = '';
/** Extra fields the refusal body carries, such as the server's code and matchedLineId. */
let refusalExtra: Record<string, unknown> = {};

afterEach(() => {
  refusal = '';
  refusalExtra = {};
  vi.unstubAllGlobals();
});

interface Call {
  url: string;
  method: string;
  body: Record<string, unknown> | null;
}

/** Stubs fetch with the real camelCase JSON the endpoints return (TaxPaymentEndpoints.cs, TaxPaymentModels.cs). */
function install(overview: object, shareholderName = 'Example Shareholder', accountList: object[] = accounts) {
  const calls: Call[] = [];
  // What the GET serves. A DELETE drops its row here, so the reload after it shows the list without that row.
  let served = overview as typeof soleOverview;
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const call: Call = {
      url,
      method: init?.method ?? 'GET',
      body: typeof init?.body === 'string' ? (JSON.parse(init.body) as Record<string, unknown>) : null,
    };
    calls.push(call);
    if (url.startsWith('/api/books/settings')) return json({ kinds: [], current: { kind: 'sole-proprietor', taxYear: 2026 } });
    if (url.startsWith('/api/tax-payments?')) return json(served);
    if (url === '/api/ledger/accounts') return json(accountList);
    if (refusal && url.startsWith('/api/tax-payments') && (call.method === 'POST' || call.method === 'PUT')) {
      return json({ error: refusal, ...refusalExtra }, 400);
    }
    if (url.startsWith('/api/links/candidates')) return json([{ entryId: 'ent-9', date: '2026-04-10', accountName: 'Owner Draws', amount: -1500, memo: 'IRS' }]);
    if (url === '/api/tax-payments' && call.method === 'POST') return json({ id: 'tp-new', ...call.body, entryMode: 'posted' });
    if (url === '/api/shareholders' && call.method === 'POST') return json({ id: 'sh-new', name: shareholderName });
    if (url === '/api/papers' && call.method === 'POST') return json({ ids: ['paper-new'] });
    if (url === '/api/tax-payments/tp-1' && call.method === 'PUT') return json(row({}));
    if (url === '/api/tax-payments/tp-1' && call.method === 'DELETE') {
      served = { ...served, payments: served.payments.filter((p) => p.id !== 'tp-1') };
      return json({ removed: 'tp-1' });
    }
    return json({ error: `unexpected ${call.method} ${url}` }, 404);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

const accounts = [
  { accountId: 'a-bank', code: '1000', name: 'Operating Checking', type: 'asset', isActive: true, accountKind: 'bank' },
  { accountId: 'a-card', code: '2000', name: 'Business Card', type: 'liability', isActive: true, accountKind: 'creditcard' },
  { accountId: 'a-rent', code: '5700', name: 'Rent', type: 'expense', isActive: true, accountKind: null },
  { accountId: 'a-5600', code: '5600', name: 'Taxes and Licenses', type: 'expense', isActive: true, accountKind: null },
  { accountId: 'a-fed', code: '3900', name: 'Preparer Tax Account', type: 'equity', isActive: true, accountKind: null },
];

const quarters = [
  { quarter: 1, federal: 1800, state: 0 },
  { quarter: 2, federal: 0, state: 400 },
  { quarter: 3, federal: 0, state: 0 },
  { quarter: 4, federal: 0, state: 0 },
];

const row = (overrides: object) => ({
  id: 'tp-1',
  taxYear: 2026,
  datePaid: '2026-04-10',
  quarter: 1,
  who: 'you',
  shareholderId: null,
  shareholderName: null,
  federal: true,
  stateName: null,
  type: 'estimated',
  amount: 1500,
  confirmation: 'SAMPLE-0001',
  paidFromAccountId: 'a-bank',
  companyAccountId: null,
  paperId: 'paper-1',
  entryId: 'ent-1',
  entryMode: 'posted',
  ...overrides,
});

const soleOverview = {
  taxYear: 2026,
  booksKind: 'sole-proprietor',
  federalTotal: 1800,
  stateTotal: 400,
  quarters,
  payments: [
    row({}),
    row({ id: 'tp-2', datePaid: '2026-04-15', type: 'overpayment', amount: 300, paperId: null, paidFromAccountId: null, entryId: null, entryMode: 'recordOnly' }),
    row({ id: 'tp-3', quarter: 2, federal: false, stateName: 'Example State', amount: 400, paperId: null, paidFromAccountId: null, entryId: null, entryMode: 'recordOnly' }),
  ],
  shareholders: [],
};

const sCorpOverview = {
  ...soleOverview,
  booksKind: 's-corporation',
  payments: [],
  federalTotal: 0,
  stateTotal: 0,
  quarters: quarters.map((q) => ({ ...q, federal: 0, state: 0 })),
  shareholders: [{ id: 'sh-1', name: 'Example Shareholder' }],
};

const householdOverview = { ...soleOverview, booksKind: 'household' };

const addBodyKeys = [
  'amount', 'companyAccountId', 'confirmation', 'datePaid', 'entry', 'federal', 'paidFromAccountId', 'paperId',
  'quarter', 'shareholderId', 'stateName', 'taxYear', 'type', 'who',
];

describe('TaxPaymentsScreen, sole proprietor books', () => {
  it('shows federal and state totals apart, the list, and the proof of each payment', async () => {
    install(soleOverview);
    render(<TaxPaymentsScreen />);

    const federal = await screen.findByText('IRS (federal) total');
    expect(federal.parentElement?.textContent).toContain('$1,800.00');
    expect(screen.getByText('State total').parentElement?.textContent).toContain('$400.00');
    expect(screen.getByText('In paper inbox')).toBeTruthy();
    expect(screen.getAllByText('None attached')).toHaveLength(2);
    expect(screen.queryByText(/withheld/i)).toBeNull();
    expect(await brokenRules(document.querySelector<HTMLElement>('.tax-payments') ?? document.body)).toEqual([]);
  });

  it('offers You and Spouse, and refuses to save an empty amount or date', async () => {
    const calls = install(soleOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    const who = within(screen.getByLabelText('Who it is for')).getAllByRole('option').map((o) => o.textContent);
    expect(who).toEqual(['Choose one', 'You', 'Spouse']);

    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    expect(await screen.findByText('Enter an amount, like 1500.00.')).toBeTruthy();
    expect(screen.getByText('Choose the date you paid.')).toBeTruthy();
    expect(calls.some((c) => c.method === 'POST')).toBe(false);
  });

  it('posts a federal estimate from the business bank with no owner-draw account in the body', async () => {
    const calls = install(soleOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fireEvent.change(screen.getByLabelText('Who it is for'), { target: { value: 'you' } });
    fireEvent.change(screen.getByLabelText('Paid to'), { target: { value: 'federal' } });
    fireEvent.change(screen.getByLabelText('Quarter it counts toward'), { target: { value: '3' } });
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2026-09-11' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '1500.00' } });
    fireEvent.change(screen.getByLabelText('Paid from'), { target: { value: 'a-bank' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));

    await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.url === '/api/tax-payments')).toBe(true));
    const body = calls.find((c) => c.method === 'POST' && c.url === '/api/tax-payments')?.body ?? {};
    expect(Object.keys(body).sort()).toEqual(addBodyKeys);
    expect(body).toMatchObject({ taxYear: 2026, who: 'you', federal: true, quarter: 3, amount: 1500, paidFromAccountId: 'a-bank', entry: { mode: 'new' } });
    expect(await screen.findByText('Payment saved.')).toBeTruthy();
  });

  it('records an overpayment from a personal account with no entry', async () => {
    const calls = install(soleOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fireEvent.change(screen.getByLabelText('Who it is for'), { target: { value: 'spouse' } });
    fireEvent.change(screen.getByLabelText('Paid to'), { target: { value: 'federal' } });
    fireEvent.change(screen.getByLabelText('Payment type'), { target: { value: 'overpayment' } });
    fireEvent.change(screen.getByLabelText('Quarter it counts toward'), { target: { value: '1' } });
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2026-04-15' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '300' } });
    fireEvent.change(screen.getByLabelText('Paid from'), { target: { value: 'personal' } });
    expect(screen.queryByLabelText('Post new entry')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));

    await waitFor(() => expect(calls.some((c) => c.method === 'POST')).toBe(true));
    const body = calls.find((c) => c.method === 'POST')?.body ?? {};
    expect(body).toMatchObject({ who: 'spouse', type: 'overpayment', paidFromAccountId: null, entry: null });
  });
});

describe('TaxPaymentsScreen, S corporation books', () => {
  it('offers a shareholder or the company, and lists only federal accounts that are not expenses or banks', async () => {
    install(sCorpOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    const who = within(screen.getByLabelText('Who it is for')).getAllByRole('option').map((o) => o.textContent);
    expect(who).toEqual(['Choose one', 'A shareholder', 'The company only']);

    fireEvent.change(screen.getByLabelText('Who it is for'), { target: { value: 'company' } });
    fireEvent.change(screen.getByLabelText('Paid to'), { target: { value: 'federal' } });
    const federal = within(screen.getByLabelText('Company federal tax account')).getAllByRole('option').map((o) => o.textContent);
    expect(federal).toEqual(['Choose one', '3900 Preparer Tax Account']);
  });

  it('adds a shareholder name and posts a shareholder payment without a client owner-draw id', async () => {
    const calls = install(sCorpOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fireEvent.change(screen.getByLabelText('Who it is for'), { target: { value: 'shareholder' } });
    fireEvent.change(screen.getByLabelText('Add shareholder name'), { target: { value: 'Example Shareholder' } });
    fireEvent.click(screen.getByRole('button', { name: 'Add shareholder' }));
    await waitFor(() => expect(calls.some((c) => c.url === '/api/shareholders')).toBe(true));
    expect(calls.find((c) => c.url === '/api/shareholders')?.body).toEqual({ name: 'Example Shareholder' });

    fireEvent.change(screen.getByLabelText('Paid to'), { target: { value: 'state' } });
    fireEvent.change(screen.getByLabelText('State name'), { target: { value: 'Example State' } });
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2026-06-12' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '400' } });
    fireEvent.change(screen.getByLabelText('Paid from'), { target: { value: 'a-bank' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));

    await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.url === '/api/tax-payments')).toBe(true));
    const body = calls.find((c) => c.method === 'POST' && c.url === '/api/tax-payments')?.body ?? {};
    expect(body).toMatchObject({ who: 'shareholder', shareholderId: 'sh-new', federal: false, stateName: 'Example State', entry: { mode: 'new' } });
    expect(Object.keys(body).sort()).toEqual(addBodyKeys);
  });
});

describe('TaxPaymentsScreen, household books', () => {
  it('offers only "Use an entry already in books", and records a payment with no entry by default', async () => {
    const calls = install(householdOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    expect(screen.queryByLabelText('Post new entry')).toBeNull();
    expect(screen.getByLabelText('Use an entry already in books')).toBeTruthy();
    const who = within(screen.getByLabelText('Who it is for')).getAllByRole('option').map((o) => o.textContent);
    expect(who).toEqual(['Choose one', 'You', 'Spouse']);

    fireEvent.change(screen.getByLabelText('Who it is for'), { target: { value: 'you' } });
    fireEvent.change(screen.getByLabelText('Paid to'), { target: { value: 'federal' } });
    fireEvent.change(screen.getByLabelText('Quarter it counts toward'), { target: { value: '1' } });
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2026-04-10' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '1500' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));

    await waitFor(() => expect(calls.some((c) => c.method === 'POST')).toBe(true));
    const body = calls.find((c) => c.method === 'POST')?.body ?? {};
    expect(body).toMatchObject({ who: 'you', federal: true, entry: null });
  });
});

describe('TaxPaymentsScreen, change, delete and attach', () => {
  const open = async (overview: object = soleOverview) => {
    const calls = install(overview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');
    await waitFor(() => expect(calls.some((c) => c.url.includes('taxYear=2026'))).toBe(true));
    return calls;
  };

  it.each([
    ['posted', { mode: 'new' }],
    ['linked', { mode: 'existing', entryId: 'ent-1' }],
    ['recordOnly', null],
  ])('changes a %s payment, keeping the fields the form does not show', async (entryMode, entry) => {
    const calls = await open({ ...soleOverview, payments: [row({ entryMode })] });

    fireEvent.click(screen.getByRole('button', { name: 'Edit payment 1' }));
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '1600' } });
    fireEvent.change(screen.getByLabelText('Quarter it counts toward'), { target: { value: '2' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));

    await waitFor(() => expect(screen.queryByRole('button', { name: 'Save changes' })).toBeNull());
    const put = calls.find((c) => c.method === 'PUT');
    expect(put?.url).toBe('/api/tax-payments/tp-1');
    expect(put?.body).toMatchObject({ amount: 1600, quarter: 2, datePaid: '2026-04-10', paperId: 'paper-1', confirmation: 'SAMPLE-0001', paidFromAccountId: 'a-bank', entry });
  });

  it('deletes only after the confirmation, and "Keep payment" sends nothing', async () => {
    const calls = await open();

    fireEvent.click(screen.getByRole('button', { name: 'Delete payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Keep payment' }));
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false);

    fireEvent.click(screen.getByRole('button', { name: 'Delete payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Delete payment' }));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Keep payment' })).toBeNull());
    expect(calls.filter((c) => c.method === 'DELETE').map((c) => c.url)).toEqual(['/api/tax-payments/tp-1']);
  });

  it('uploads the confirmation and saves its paper id with the payment', async () => {
    const calls = await open();

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2026-04-10' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '300' } });
    const file = new File(['sample'], 'confirmation.pdf', { type: 'application/pdf' });
    fireEvent.change(screen.getByLabelText('Confirmation file'), { target: { files: [file] } });
    expect(await screen.findByText('Confirmation attached.')).toBeTruthy();
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));

    await waitFor(() => expect(calls.some((c) => c.url === '/api/tax-payments' && c.method === 'POST')).toBe(true));
    const body = calls.find((c) => c.url === '/api/tax-payments' && c.method === 'POST')?.body;
    expect(body).toMatchObject({ paperId: 'paper-new' });
  });

  // WCAG 2.4.3: when the control a key press came from goes away, focus must not fall back to the body.
  // The count before the action varies: a book year other than the calendar year costs one extra load.
  const reloads = (calls: Call[]) => calls.filter((c) => c.url.startsWith('/api/tax-payments?')).length;

  it('after Save changes, focuses that row\'s Edit button once the reload has landed', async () => {
    const calls = await open();
    const before = reloads(calls);

    fireEvent.click(screen.getByRole('button', { name: 'Edit payment 1' }));
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '1600' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));

    await waitFor(() => expect(reloads(calls)).toBe(before + 1));
    await waitFor(() => expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Edit payment 1' })));
  });

  it('after Cancel, focuses that row\'s Edit button', async () => {
    await open();

    fireEvent.click(screen.getByRole('button', { name: 'Edit payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Edit payment 1' }));
  });

  it('after Keep payment, focuses that row\'s Delete button', async () => {
    await open();

    fireEvent.click(screen.getByRole('button', { name: 'Delete payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Keep payment' }));
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Delete payment 1' }));
  });

  it('after Delete payment, the row is gone and focus lands on the Payments heading after the reload', async () => {
    const calls = await open();
    const before = reloads(calls);

    fireEvent.click(screen.getByRole('button', { name: 'Delete payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Delete payment' }));

    await waitFor(() => expect(reloads(calls)).toBe(before + 1));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Delete payment 3' })).toBeNull());
    await waitFor(() => expect(document.activeElement).toBe(screen.getByRole('heading', { name: 'Payments' })));
  });

  it('after deleting the only payment, the list unmounts and focus still lands on the heading', async () => {
    const calls = await open({ ...soleOverview, payments: [row({})] });
    const before = reloads(calls);

    fireEvent.click(screen.getByRole('button', { name: 'Delete payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Delete payment' }));

    await waitFor(() => expect(screen.getByText('No payments yet. Record your first payment below.')).toBeTruthy());
    expect(reloads(calls)).toBe(before + 1);
    await waitFor(() => expect(document.activeElement).toBe(screen.getByRole('heading', { name: 'Payments' })));
  });
});

// WCAG 4.1.3: one status region stays mounted, and only its text changes, so screen readers announce every message.
describe('TaxPaymentsScreen, first load', () => {
  it('waits for the books year and loads that year once, never the calendar year first', async () => {
    // A book year that is not this calendar year: a screen that loads the calendar year first makes a second read.
    const bookYear = new Date().getFullYear() - 1;
    const loaded: string[] = [];
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (url.startsWith('/api/books/settings')) return json({ kinds: [], current: { kind: 'sole-proprietor', taxYear: bookYear } });
      if (url.startsWith('/api/tax-payments?')) {
        loaded.push(url);
        return json({ ...soleOverview, taxYear: bookYear, payments: [] });
      }
      if (url === '/api/ledger/accounts') return json(accounts);
      return json({ error: `unexpected ${url}` }, 404);
    }));
    render(<TaxPaymentsScreen />);

    await screen.findByText('IRS (federal) total');
    expect(loaded).toEqual([expect.stringContaining(`taxYear=${bookYear}`)]);
  });
});

describe('TaxPaymentsScreen, status region', () => {
  it('keeps the same status node through loading, attaching and saving', async () => {
    install(soleOverview);
    render(<TaxPaymentsScreen />);

    const status = screen.getByRole('status');
    expect(status.textContent).toBe('Loading your payments…');

    await screen.findByText('IRS (federal) total');
    expect(screen.getByRole('status')).toBe(status);
    expect(status.textContent).toBe('');

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2026-04-10' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '300' } });
    fireEvent.change(screen.getByLabelText('Confirmation file'), {
      target: { files: [new File(['sample'], 'confirmation.pdf', { type: 'application/pdf' })] },
    });
    await waitFor(() => expect(status.textContent).toBe('Confirmation attached.'));

    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    await waitFor(() => expect(status.textContent).toBe('Payment saved.'));
    expect(screen.getByRole('status')).toBe(status);
  });
});

// C: the company account pickers must hide bank and credit card accounts (in both spellings of the kind).
describe('TaxPaymentsScreen, company account pickers', () => {
  it('leaves bank and card accounts out of the company federal list, and expenses and 5600 too', async () => {
    install(sCorpOverview, 'Example Shareholder', [
      { accountId: 'a-bank', code: '1000', name: 'Operating Checking', type: 'asset', isActive: true, accountKind: 'bank' },
      { accountId: 'a-card', code: '2000', name: 'Business Card', type: 'liability', isActive: true, accountKind: 'creditCard' },
      { accountId: 'a-card-open', code: '2100', name: 'Old Card', type: 'liability', isActive: true, accountKind: null },
      { accountId: 'a-rent', code: '5700', name: 'Rent', type: 'expense', isActive: true, accountKind: null },
      { accountId: 'a-5600', code: '5600', name: 'Taxes and Licenses', type: 'expense', isActive: true, accountKind: null },
      { accountId: 'a-fed', code: '3900', name: 'Preparer Tax Account', type: 'equity', isActive: true, accountKind: null },
    ]);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fireEvent.change(screen.getByLabelText('Who it is for'), { target: { value: 'company' } });
    fireEvent.change(screen.getByLabelText('Paid to'), { target: { value: 'federal' } });
    const federal = within(screen.getByLabelText('Company federal tax account')).getAllByRole('option').map((o) => o.textContent);
    expect(federal).toEqual(['Choose one', '3900 Preparer Tax Account']);
  });

  it('leaves income accounts out of both company lists', async () => {
    install(sCorpOverview, 'Example Shareholder', [
      { accountId: 'a-sales', code: '4000', name: 'Sales', type: 'revenue', isActive: true, accountKind: null },
      { accountId: 'a-fed', code: '3900', name: 'Preparer Tax Account', type: 'equity', isActive: true, accountKind: null },
    ]);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');

    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fireEvent.change(screen.getByLabelText('Who it is for'), { target: { value: 'company' } });
    for (const [paidTo, label] of [['federal', 'Company federal tax account'], ['state', 'Company state tax account']]) {
      fireEvent.change(screen.getByLabelText('Paid to'), { target: { value: paidTo } });
      const names = within(screen.getByLabelText(label)).getAllByRole('option').map((o) => o.textContent);
      expect(names).toEqual(['Choose one', '3900 Preparer Tax Account']);
    }
  });
});

describe('TaxPaymentsScreen, reversed entry', () => {
  it('says a payment whose entry was reversed is not counted', async () => {
    install({ ...soleOverview, payments: [row({ entryReversed: true })] });
    render(<TaxPaymentsScreen />);
    expect(await screen.findByText('Entry reversed, not counted')).toBeTruthy();
  });
});

describe('TaxPaymentsScreen, delete confirmation focus', () => {
  it('moves focus into the confirmation, on the safe choice', async () => {
    install(soleOverview);
    render(<TaxPaymentsScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Delete payment 1' }));
    expect(document.activeElement).toBe(screen.getByRole('button', { name: 'Keep payment' }));
  });
});

describe('TaxPaymentsScreen, possible duplicate offers', () => {
  const matches = 'A bank line already matches this payment. Use that bank line, or say it is a different payment.';
  const offer = (lineId: string) => {
    refusal = matches;
    refusalExtra = { code: 'possible_duplicate', matchedLineId: lineId, matched: { date: '2026-09-10', amount: -1500, memo: 'IRS USATAXPYMT' } };
  };
  const lastPost = (calls: Call[]) => calls.filter((c) => c.method === 'POST' && c.url === '/api/tax-payments').slice(-1)[0]?.body;
  const fillFederal = () => {
    fireEvent.change(screen.getByLabelText('Who it is for'), { target: { value: 'you' } });
    fireEvent.change(screen.getByLabelText('Paid to'), { target: { value: 'federal' } });
    fireEvent.change(screen.getByLabelText('Quarter it counts toward'), { target: { value: '3' } });
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2026-09-11' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '1500.00' } });
    fireEvent.change(screen.getByLabelText('Paid from'), { target: { value: 'a-bank' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));
  };

  it('shows the server sentence and both choices for the real {error, code, matchedLineId} shape', async () => {
    offer('line-1');
    install(soleOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');
    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fillFederal();
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));

    expect((await screen.findByRole('alert')).textContent).toBe(matches);
    expect(screen.getByRole('button', { name: 'Use this bank line' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'This is a different payment' })).toBeTruthy();
    expect(screen.getByText(/^Matching entry:/).textContent)
      .toBe(`Matching entry: ${appDate('2026-09-10')}, $1,500.00, IRS USATAXPYMT`);
  });

  it('"Use this bank line" resubmits with that line as the entry, and nothing else changes', async () => {
    offer('line-1');
    const calls = install(soleOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');
    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fillFederal();
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    await screen.findByRole('button', { name: 'Use this bank line' });

    refusal = '';
    fireEvent.click(screen.getByRole('button', { name: 'Use this bank line' }));

    await waitFor(() => expect(lastPost(calls)?.entry).toEqual({ mode: 'existing', entryId: 'line-1' }));
    expect(lastPost(calls)).not.toHaveProperty('differentFromLineIds');
    expect(await screen.findByText('Payment saved.')).toBeTruthy();
  });

  it('"This is a different payment" asks first, then sends the line as a new entry', async () => {
    offer('line-1');
    const calls = install(soleOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');
    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fillFederal();
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    await screen.findByRole('button', { name: 'This is a different payment' });

    fireEvent.click(screen.getByRole('button', { name: 'This is a different payment' }));
    expect(calls.filter((c) => c.method === 'POST')).toHaveLength(1);

    refusal = '';
    fireEvent.click(screen.getByRole('button', { name: 'Save as a different payment' }));
    await waitFor(() => expect(lastPost(calls)).toMatchObject({ entry: { mode: 'new' }, differentFromLineIds: ['line-1'] }));
  });

  it('keeps every confirmed line when a second matching line comes back', async () => {
    offer('line-1');
    const calls = install(soleOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');
    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fillFederal();
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    await screen.findByRole('button', { name: 'This is a different payment' });

    refusalExtra = { code: 'possible_duplicate', matchedLineId: 'line-2' };
    fireEvent.click(screen.getByRole('button', { name: 'This is a different payment' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save as a different payment' }));
    await waitFor(() => expect(lastPost(calls)?.differentFromLineIds).toEqual(['line-1']));
    expect((await screen.findByRole('alert')).textContent).toBe(matches);

    refusal = '';
    fireEvent.click(screen.getByRole('button', { name: 'This is a different payment' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save as a different payment' }));
    await waitFor(() => expect(lastPost(calls)).toMatchObject({ differentFromLineIds: ['line-1', 'line-2'] }));
  });

  it('changing the amount clears the offer', async () => {
    offer('line-1');
    install(soleOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');
    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fillFederal();
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    await screen.findByRole('button', { name: 'Use this bank line' });

    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '900.00' } });

    expect(screen.queryByRole('button', { name: 'Use this bank line' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'This is a different payment' })).toBeNull();
  });

  it('offers nothing for the matching sentence when the server sends no code', async () => {
    refusal = matches;
    install(soleOverview);
    render(<TaxPaymentsScreen />);
    await screen.findByText('IRS (federal) total');
    fireEvent.click(screen.getByRole('button', { name: 'Add payment' }));
    fillFederal();
    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));

    expect((await screen.findByRole('alert')).textContent).toBe(matches);
    expect(screen.queryByRole('button', { name: 'Use this bank line' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'This is a different payment' })).toBeNull();
  });

  it('shows the date, amount and memo of the match before anything is confirmed', async () => {
    offer('line-1');
    install({ ...soleOverview, payments: [row({})] });
    render(<TaxPaymentsScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Edit payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));
    await screen.findByRole('button', { name: 'Use this bank line' });
    const shown = screen.getByText(/^Matching entry:/).textContent;
    expect(shown).toContain('$1,500.00');
    expect(shown).toContain('IRS USATAXPYMT');
    expect(shown).toContain(appDate('2026-09-10'));
  });

  it('in the edit form, "Use this bank line" sends that line as the entry', async () => {
    offer('line-1');
    const calls = install({ ...soleOverview, payments: [row({})] });
    render(<TaxPaymentsScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Edit payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Use this bank line' }));
    await waitFor(() => expect(calls.filter((c) => c.method === 'PUT').slice(-1)[0]?.body?.entry).toEqual({ mode: 'existing', entryId: 'line-1' }));
  });

  it('in the edit form, lets you pick a different entry yourself after the refusal', async () => {
    offer('line-1');
    const calls = install({ ...soleOverview, payments: [row({})] });
    render(<TaxPaymentsScreen />);
    const puts = () => calls.filter((c) => c.method === 'PUT');
    fireEvent.click(await screen.findByRole('button', { name: 'Edit payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));
    fireEvent.click(await screen.findByRole('button', { name: 'Use an entry already in books' }));

    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));
    expect((await screen.findByRole('alert')).textContent).toBe('Choose the entry already in your books.');
    expect(puts()).toHaveLength(1);

    const picker = () => screen.getByLabelText(/Entry already in books \(same amount/) as HTMLSelectElement;
    await screen.findByRole('option', { name: /Owner Draws/ });
    fireEvent.change(picker(), { target: { value: 'ent-9' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '1600' } });
    await screen.findByRole('option', { name: /Owner Draws/ });
    expect(picker().value).toBe('');
    fireEvent.change(picker(), { target: { value: 'ent-9' } });
    refusal = '';
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));
    await waitFor(() => expect(puts().slice(-1)[0]?.body?.entry).toEqual({ mode: 'existing', entryId: 'ent-9' }));
  });
});

describe('TaxPaymentsScreen, server refusals', () => {

  it('shows why a reversed payment cannot be changed', async () => {
    refusal = "This payment's entry was reversed, so it can't be changed. Delete the payment, then add it again.";
    install({ ...soleOverview, payments: [row({ entryReversed: true })] });
    render(<TaxPaymentsScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Edit payment 1' }));
    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }));
    expect((await screen.findByRole('alert')).textContent).toBe(refusal);
    expect(screen.queryByRole('button', { name: 'Use an entry already in books' })).toBeNull();
  });
});
