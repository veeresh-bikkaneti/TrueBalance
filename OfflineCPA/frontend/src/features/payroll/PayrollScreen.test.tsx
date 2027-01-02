import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

// eslint-disable-next-line no-restricted-imports
import { brokenRules } from '../../test-a11y';
import { downloadRawFile } from '../../shared/backups';
import { PayrollScreen } from './PayrollScreen';

vi.mock('../../shared/backups', async (importOriginal) => ({
  ...(await importOriginal<Record<string, unknown>>()),
  downloadRawFile: vi.fn(async () => undefined),
}));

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
 * Synthetic books. Each object is the camelCase JSON that PayrollEndpoints.cs serializes: PayrollYearSummary (PayrollYear.cs),
 * PostPayrollResult (Payroll.cs), and PayrollTaxPreview and PayrollTaxSaved (PayrollTaxPayments.cs). Names are generic placeholders.
 */
const YEAR = new Date().getFullYear() - 1;
const cash = { accountId: 'a-cash', code: '1000', name: 'Cash' };
const federal = { accountId: 'a-2210', code: '2210', name: 'Federal Income Tax Withholding Payable', balance: 1600 };
const socialSecurity = { accountId: 'a-2230', code: '2230', name: 'Social Security Tax Payable', balance: 1984 };
const medicare = { accountId: 'a-2240', code: '2240', name: 'Medicare Tax Payable', balance: 464 };
const wages = { accountId: 'a-6100', code: '6100', name: 'Wages' };

const quarter = (q: number, matches = true) => ({
  quarter: q,
  runs: 6,
  wages: 16000,
  federalWithheld: 1600,
  socialSecurityAndMedicare: 2448,
  form941Deposit: 4048,
  stateIncomeWithheld: 0,
  recordedLines: 4048,
  ledgerCredits: matches ? 4048 : 0,
  matches,
  owed941: q === 4 ? 4048 : 0,
  owedStateIncome: 0,
});

const emptyQuarter = (q: number) => ({
  quarter: q,
  runs: 0,
  wages: 0,
  federalWithheld: 0,
  socialSecurityAndMedicare: 0,
  form941Deposit: 0,
  stateIncomeWithheld: 0,
  recordedLines: 0,
  ledgerCredits: 0,
  matches: true,
  owed941: 0,
  owedStateIncome: 0,
});

/** Two people, 24 runs, Q4 still owed. Matches the mockup's figures. */
const yearSummary = {
  year: YEAR,
  wagesPaid: 64000,
  runCount: 24,
  people: [
    {
      personLabel: 'Shareholder A (officer)',
      box1Wages: 40000,
      box2FederalWithheld: 4000,
      box3SocialSecurityWages: 40000,
      box4SocialSecurityWithheld: 2480,
      box5MedicareWages: 40000,
      box6MedicareWithheld: 580,
      needsDetails: false,
    },
    {
      personLabel: 'Employee B',
      box1Wages: 24000,
      box2FederalWithheld: 2400,
      box3SocialSecurityWages: 24000,
      box4SocialSecurityWithheld: 1488,
      box5MedicareWages: 24000,
      box6MedicareWithheld: 348,
      needsDetails: false,
    },
  ],
  quarters: [1, 2, 3, 4].map((q) => quarter(q)),
  form940Total: 84,
  owed940: 0,
  totalOwed: 4048,
  payrollAccounts: [federal, socialSecurity, medicare],
  bankAccounts: [cash],
  expenseAccounts: [wages],
};

const line = (accountId: string, code: string, name: string, memo: string, debit: number, credit: number) => ({
  accountId,
  code,
  name,
  willBeAdded: false,
  memo,
  debit,
  credit,
});

const taxMemo = `Form 941 Q4 ${YEAR} payment`;

const taxPreview = {
  entry: {
    lines: [
      line('a-2210', '2210', federal.name, taxMemo, 1600, 0),
      line('a-2230', '2230', socialSecurity.name, taxMemo, 1984, 0),
      line('a-2240', '2240', medicare.name, taxMemo, 464, 0),
      line('a-cash', '1000', 'Cash', taxMemo, 0, 4048),
    ],
    debit: 4048,
    credit: 4048,
    balances: true,
  },
  owed: 4048,
  limit: 4048,
};

const taxSaved = { paymentId: 'pay-1', entryId: 'ent-tax-1' };
const runSaved = { payrollId: 'run-1', entryId: 'ent-run-1', gross: 2000, net: 1500, withheld: 500, employerTax: 0 };

/** Stubs fetch by path. Every call is recorded so a test can check what was and was not sent. */
function install(overrides: Record<string, unknown> = {}) {
  const calls: Call[] = [];
  const responses: Record<string, unknown> = {
    '/api/payroll/year': yearSummary,
    '/api/payroll/taxes/preview': taxPreview,
    '/api/payroll/taxes': taxSaved,
    '/api/payroll': runSaved,
    ...overrides,
  };
  const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
    const method = init?.method ?? 'GET';
    const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as Record<string, unknown>) : null;
    calls.push({ url, method, body });
    const path = url.split('?')[0];
    if (refusal && refusal.path === path) return json({ error: refusal.message }, 400);
    if (path in responses) return json(responses[path]);
    return json({ error: `unexpected ${method} ${url}` }, 404);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

const postsTo = (calls: Call[], path: string) => calls.filter((c) => c.method === 'POST' && c.url === path);

describe('PayrollScreen', () => {
  it('empty: no runs shows the prompt and posts nothing', async () => {
    const calls = install({
      '/api/payroll/year': {
        ...yearSummary,
        runCount: 0,
        wagesPaid: 0,
        people: [],
        quarters: [1, 2, 3, 4].map(emptyQuarter),
        form940Total: 0,
        totalOwed: 0,
      },
    });
    render(<PayrollScreen />);

    expect(await screen.findByText(`No payroll runs posted for ${YEAR} yet. Record a payroll run below.`)).toBeTruthy();
    expect(screen.queryByText('W-2 totals for each person')).toBeNull();
    expect(calls.filter((c) => c.method === 'POST')).toHaveLength(0);
  });

  it('error: a refused year load shows the server sentence', async () => {
    refusal = { path: '/api/payroll/year', message: 'That year is not one this book covers.' };
    install();
    render(<PayrollScreen />);

    expect((await screen.findByRole('alert')).textContent).toBe(refusal.message);
  });

  it('totals: a quarter that does not match shows the warning and names the gap', async () => {
    install({ '/api/payroll/year': { ...yearSummary, quarters: [1, 2, 3, 4].map((q) => quarter(q, q !== 2)) } });
    render(<PayrollScreen />);

    expect(await screen.findByText('Totals do not match')).toBeTruthy();
    expect(screen.getAllByText('Matches')).toHaveLength(3);
    expect(screen.getByText(/^Q2 does not match the books/)).toBeTruthy();
  });

  it('pay taxes: the Dr and Cr preview balances, nothing posts until Save, then saved with the split', async () => {
    const calls = install();
    render(<PayrollScreen />);
    await screen.findByLabelText('Paid from');

    fireEvent.change(screen.getByLabelText('What you are paying'), { target: { value: '941-4' } });
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2027-01-15' } });
    fireEvent.change(screen.getByLabelText('Paid from'), { target: { value: 'a-cash' } });
    fireEvent.change(screen.getByLabelText('Paying now on 2210 Federal Income Tax Withholding Payable'), { target: { value: '1600.00' } });
    fireEvent.change(screen.getByLabelText('Paying now on 2230 Social Security Tax Payable'), { target: { value: '1984.00' } });
    fireEvent.change(screen.getByLabelText('Paying now on 2240 Medicare Tax Payable'), { target: { value: '464.00' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));

    expect(await screen.findByText('Balances')).toBeTruthy();
    expect(await brokenRules(document.querySelector<HTMLElement>('.payroll') ?? document.body)).toEqual([]);
    expect(postsTo(calls, '/api/payroll/taxes')).toHaveLength(0);

    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    expect(await screen.findByText(`Payment saved. $4,048.00 paid toward Form 941 Q4 ${YEAR}.`)).toBeTruthy();
    expect(postsTo(calls, '/api/payroll/taxes')[0]?.body).toEqual({
      datePaid: '2027-01-15',
      form: '941',
      year: YEAR,
      quarter: 4,
      paidFromAccountId: 'a-cash',
      lines: [
        { accountId: 'a-2210', amount: 1600 },
        { accountId: 'a-2230', amount: 1984 },
        { accountId: 'a-2240', amount: 464 },
      ],
      entry: { mode: 'new' },
      confirmation: null,
    });
  });

  it('balance: each payroll account shows what is owed on it, beside Paying now', async () => {
    install();
    render(<PayrollScreen />);
    await screen.findByLabelText('Paid from');

    expect(screen.getByRole('columnheader', { name: 'Balance' })).toBeTruthy();
    const owed: [string, string][] = [
      ['2210', '$1,600.00'],
      ['2230', '$1,984.00'],
      ['2240', '$464.00'],
    ];
    for (const [code, text] of owed) {
      const row = screen.getByLabelText(new RegExp(`^Paying now on ${code} `)).closest('tr');
      expect(row?.querySelector('[data-label="Balance"]')?.textContent).toBe(text);
    }
  });

  it('confirmation: the number you type goes with the payment', async () => {
    const calls = install();
    render(<PayrollScreen />);
    await screen.findByLabelText('Paid from');

    fireEvent.change(screen.getByLabelText('What you are paying'), { target: { value: '941-4' } });
    fireEvent.change(screen.getByLabelText('Date paid'), { target: { value: '2027-01-15' } });
    fireEvent.change(screen.getByLabelText('Paid from'), { target: { value: 'a-cash' } });
    fireEvent.change(screen.getByLabelText('Confirmation number'), { target: { value: 'EFT-0042-QX' } });
    fireEvent.change(screen.getByLabelText('Paying now on 2210 Federal Income Tax Withholding Payable'), { target: { value: '1600.00' } });
    fireEvent.change(screen.getByLabelText('Paying now on 2230 Social Security Tax Payable'), { target: { value: '1984.00' } });
    fireEvent.change(screen.getByLabelText('Paying now on 2240 Medicare Tax Payable'), { target: { value: '464.00' } });
    fireEvent.click(screen.getByLabelText('Post new entry'));
    expect(await screen.findByText('Balances')).toBeTruthy();

    fireEvent.click(screen.getByRole('button', { name: 'Save payment' }));
    expect(await screen.findByText(`Payment saved. $4,048.00 paid toward Form 941 Q4 ${YEAR}.`)).toBeTruthy();
    expect(postsTo(calls, '/api/payroll/taxes')[0]?.body?.confirmation).toBe('EFT-0042-QX');
  });

  it('export: the year-end totals download as a CSV named for the year', async () => {
    install();
    render(<PayrollScreen />);
    fireEvent.click(await screen.findByRole('button', { name: 'Export year-end totals' }));

    await waitFor(() =>
      expect(vi.mocked(downloadRawFile)).toHaveBeenCalledWith(`/payroll/export?year=${YEAR}`, `payroll-year-end-${YEAR}.csv`),
    );
  });

  it('record a run: posts the request shape, then says it saved', async () => {
    const calls = install();
    render(<PayrollScreen />);
    await screen.findByLabelText('Gross pay ($)');

    fireEvent.change(screen.getByLabelText('Pay period start'), { target: { value: '2026-12-01' } });
    fireEvent.change(screen.getByLabelText('Pay period end'), { target: { value: '2026-12-15' } });
    fireEvent.change(screen.getByLabelText('Person (a label, never a Social Security number)'), { target: { value: 'Employee B' } });
    fireEvent.change(screen.getByLabelText('Gross pay ($)'), { target: { value: '2000.00' } });
    fireEvent.change(screen.getByLabelText('Net pay ($)'), { target: { value: '1500.00' } });
    fireEvent.change(screen.getByLabelText('Wage expense account'), { target: { value: 'a-6100' } });
    fireEvent.change(screen.getByLabelText('Net pay paid from'), { target: { value: 'a-cash' } });
    fireEvent.change(screen.getByLabelText('Payroll liability account'), { target: { value: 'a-2210' } });
    fireEvent.change(screen.getByLabelText('Line label'), { target: { value: 'Federal income tax withheld' } });
    fireEvent.change(screen.getByLabelText('Amount ($)'), { target: { value: '500.00' } });
    fireEvent.click(screen.getByRole('button', { name: 'Save payroll run' }));

    expect(await screen.findByText('Payroll run saved. Gross $2,000.00, net $1,500.00.')).toBeTruthy();
    expect(postsTo(calls, '/api/payroll')[0]?.body).toEqual({
      periodStart: '2026-12-01',
      periodEnd: '2026-12-15',
      payDate: null,
      personLabel: 'Employee B',
      gross: 2000,
      net: 1500,
      wageAccountId: 'a-6100',
      netAccountId: 'a-cash',
      box1Wages: null,
      box3Wages: null,
      box5Wages: null,
      withholdings: [
        {
          accountId: 'a-2210',
          label: 'Federal income tax withheld',
          amount: 500,
          taxType: 'FederalIncome',
          side: 'Employee',
          expenseAccountId: null,
        },
      ],
    });
  });
});
